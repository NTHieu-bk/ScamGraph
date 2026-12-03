using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Inputs;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Reports;

public sealed class ReportAnalysisWorkflowService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    RedactionAndEntityService redactionService,
    QuotaAndConcurrencyGuard quotaGuard,
    IExtractionService extractionService,
    IEmbeddingService embeddingService,
    IAssessmentService assessmentService,
    VectorSearchService vectorSearch,
    InputValidationService inputValidation,
    IOptions<DemoOptions> demoOptions,
    IOptions<AiOptions> aiOptions,
    IOptions<SecurityOptions> securityOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    public const string UserContextMarker = "[NGỮ CẢNH NGƯỜI DÙNG]";
    public const string ImageContentMarker = "[NỘI DUNG AI ĐỌC TỪ ẢNH]";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly DemoOptions _demoOpts = demoOptions.Value;
    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly SecurityOptions _secOpts = securityOptions.Value;
    private readonly FeatureFlagsOptions _features = featureFlagsOptions.Value;

    public async Task<(SubmitReportResponse Response, bool CreatedNew)> SubmitReportAsync(
        SubmitReportRequest request,
        string? idempotencyKeyHeader,
        CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKeyHeader)
            ? Guid.NewGuid().ToString("N")
            : idempotencyKeyHeader.Trim();

        if (idempotencyKey.Length > 128)
        {
            throw new ApiProblemException(422, "INVALID_IDEMPOTENCY_KEY", "Idempotency-Key quá dài", "Idempotency-Key không được vượt quá 128 ký tự.");
        }

        var existing = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.WorkspaceId == sessionContext.WorkspaceId &&
                r.ReporterSubjectId == sessionContext.ReporterSubjectId &&
                r.IdempotencyKey == idempotencyKey, ct);

        if (existing is not null)
        {
            var existingPlaceholders = JsonSerializer.Deserialize<Dictionary<string, int>>(existing.RedactionSummaryJson, JsonOpts) ?? [];
            return (new SubmitReportResponse(
                existing.Id,
                existing.Status,
                existing.SourceTextRedacted,
                existingPlaceholders,
                existing.CreatedAt), false);
        }

        var now = DateTimeOffset.UtcNow;
        var dayStart = now.AddHours(-24);
        var dailyCount = await db.Reports.CountAsync(
            r => r.WorkspaceId == sessionContext.WorkspaceId && r.CreatedAt >= dayStart,
            ct);

        if (dailyCount >= _demoOpts.MaxReportsPerDay)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "WORKSPACE_DAILY_REPORT_LIMIT",
                "Đạt giới hạn báo cáo trong ngày",
                $"Workspace demo chỉ cho phép tối đa {_demoOpts.MaxReportsPerDay} báo cáo trong 24 giờ.");
        }

        var redaction = redactionService.ValidateAndRedact(request.Text, _demoOpts.MaxReportLength);
        if (redaction.IsRejectedSensitive)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                redaction.RejectionCode ?? "INVALID_REPORT_INPUT",
                "Nội dung báo cáo không hợp lệ hoặc chứa dữ liệu nhạy cảm",
                redaction.RejectionMessage ?? "Vui lòng kiểm tra lại nội dung.");
        }

        var contentFingerprint = redactionService.ComputeExactContentFingerprint(
            request.Text,
            sessionContext.WorkspaceId,
            _secOpts.EntityHmacSecret);

        var report = new ReportEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ReporterSubjectId = sessionContext.ReporterSubjectId,
            IdempotencyKey = idempotencyKey,
            SourceTextRedacted = redaction.RedactedText,
            ContentFingerprint = contentFingerprint,
            RedactionSummaryJson = JsonSerializer.Serialize(redaction.PlaceholderCounts, JsonOpts),
            Status = DomainStates.Report.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Reports.Add(report);
        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "report_submitted",
            TargetType = "report",
            TargetId = report.Id,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Concurrent duplicate submit with same Idempotency-Key
            db.ChangeTracker.Clear();
            var concurrent = await db.Reports.AsNoTracking()
                .FirstOrDefaultAsync(r =>
                    r.WorkspaceId == sessionContext.WorkspaceId &&
                    r.ReporterSubjectId == sessionContext.ReporterSubjectId &&
                    r.IdempotencyKey == idempotencyKey, ct);
            if (concurrent is not null)
            {
                var ph = JsonSerializer.Deserialize<Dictionary<string, int>>(concurrent.RedactionSummaryJson, JsonOpts) ?? [];
                return (new SubmitReportResponse(concurrent.Id, concurrent.Status, concurrent.SourceTextRedacted, ph, concurrent.CreatedAt), false);
            }
            throw;
        }

        return (new SubmitReportResponse(
            report.Id,
            report.Status,
            report.SourceTextRedacted,
            redaction.PlaceholderCounts,
            report.CreatedAt), true);
    }

    public async Task<object> SubmitAndAnalyzeMultimodalAsync(HttpContext http, CancellationToken ct)
    {
        if (!_features.ProtectEnabled)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "FEATURE_DISABLED",
                "Tính năng ScamGraph Protect chưa được bật",
                "Tính năng kiểm tra trước giao dịch hiện đang tắt theo cấu hình hệ thống.");
        }

        sessionContext.EnsureAuthenticated();
        var workspaceId = sessionContext.WorkspaceId;
        var reporterSubjectId = sessionContext.ReporterSubjectId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var idempotencyKeyHeader = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        var idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKeyHeader)
            ? Guid.NewGuid().ToString("N")
            : idempotencyKeyHeader.Trim();

        if (idempotencyKey.Length > 128)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IDEMPOTENCY_KEY",
                "Idempotency-Key quá dài",
                "Idempotency-Key không được vượt quá 128 ký tự.");
        }

        if (!http.Request.HasFormContentType)
        {
            throw new ApiProblemException(
                StatusCodes.Status415UnsupportedMediaType,
                "UNSUPPORTED_MEDIA_TYPE",
                "Yêu cầu phải dùng multipart/form-data",
                "Vui lòng gửi nội dung kiểm tra qua biểu mẫu multipart/form-data.");
        }

        var maxReportLen = Math.Max(500, _demoOpts.MaxReportLength);
        var formOpts = new FormOptions
        {
            MultipartBodyLengthLimit = InputValidationService.MaxRequestBodyBytes,
            ValueCountLimit = 8,
            KeyLengthLimit = 64,
            ValueLengthLimit = Math.Max(16_384, maxReportLen * 4),
            MemoryBufferThreshold = InputValidationService.MaxRequestBodyBytes
        };

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(formOpts, ct);
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Kích thước dữ liệu tải lên vượt giới hạn 2 MB",
                "Dung lượng tệp ảnh tối đa cho phép là 2 MB (PNG hoặc JPEG).");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Kích thước dữ liệu tải lên vượt giới hạn 2 MB",
                "Dung lượng tệp ảnh tối đa cho phép là 2 MB (PNG hoặc JPEG).");
        }
        catch (InvalidDataException)
        {
            throw new ApiProblemException(
                StatusCodes.Status400BadRequest,
                "INVALID_MULTIPART_REQUEST",
                "Dữ liệu gửi lên không hợp lệ",
                "Biểu mẫu multipart bị lỗi hoặc vượt quá số trường cho phép.");
        }

        // Strictly reject any external image URL parameters (no remote URL fetching)
        if (form.Keys.Any(k => k.Contains("url", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "REMOTE_IMAGE_URL_FORBIDDEN",
                "Không hỗ trợ nạp ảnh qua URL bên ngoài",
                "Vì an toàn hệ thống, vui lòng tải trực tiếp tệp ảnh PNG hoặc JPEG giả lập từ thiết bị.");
        }

        var syntheticConfirmed = form["syntheticConfirmed"].FirstOrDefault();
        if (!string.Equals(syntheticConfirmed, "true", StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "SYNTHETIC_CONFIRMATION_REQUIRED",
                "Chưa xác nhận chỉ sử dụng dữ liệu giả lập",
                "Vui lòng tích xác nhận dữ liệu chỉ mang tính giả lập (không chứa OTP, mật khẩu hay số thẻ thật) và đồng ý gửi nhà cung cấp AI phân tích.");
        }

        var rawText = form["text"].FirstOrDefault() ?? string.Empty;
        var hasUserText = !string.IsNullOrWhiteSpace(rawText);

        if (form.Files.Count > 1)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "EXACTLY_ONE_IMAGE_REQUIRED",
                "Chỉ hỗ trợ tối đa một ảnh mỗi lượt",
                "Mỗi lượt kiểm tra chỉ cho phép đính kèm duy nhất 1 tệp ảnh PNG hoặc JPEG.");
        }

        IFormFile? imageFile = form.Files.Count == 1 ? form.Files[0] : null;
        if (imageFile is not null)
        {
            if (!_features.ImageInputEnabled)
            {
                throw new ApiProblemException(
                    StatusCodes.Status404NotFound,
                    "FEATURE_DISABLED",
                    "Tính năng phân tích ảnh chưa được bật",
                    "Tính năng gửi ảnh chụp màn hình hiện đang tắt theo cấu hình hệ thống.");
            }

            if (!string.Equals(imageFile.Name, "image", StringComparison.Ordinal))
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "INVALID_IMAGE_FIELD",
                    "Tên trường tệp ảnh không hợp lệ",
                    "Tệp ảnh phải được gửi dưới trường 'image'.");
            }

            if (imageFile.Length <= 0)
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "INVALID_IMAGE",
                    "Tệp ảnh rỗng",
                    "Vui lòng chọn một ảnh PNG hoặc JPEG hợp lệ.");
            }

            if (imageFile.Length > InputValidationService.MaxImageFileBytes)
            {
                throw new ApiProblemException(
                    StatusCodes.Status413PayloadTooLarge,
                    "INPUT_IMAGE_TOO_LARGE",
                    "Ảnh vượt quá giới hạn 2 MB",
                    "Vui lòng chọn ảnh có dung lượng tối đa 2 MB.");
            }

            var ext = Path.GetExtension(imageFile.FileName ?? string.Empty).ToLowerInvariant();
            if (!string.IsNullOrEmpty(ext) && ext is not (".png" or ".jpg" or ".jpeg"))
            {
                throw new ApiProblemException(
                    StatusCodes.Status415UnsupportedMediaType,
                    "UNSUPPORTED_IMAGE_TYPE",
                    "Định dạng ảnh không được hỗ trợ",
                    "Chỉ chấp nhận tệp ảnh .png, .jpg hoặc .jpeg.");
            }
        }

        if (!hasUserText && imageFile is null)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "EMPTY_REPORT",
                "Thiếu nội dung kiểm tra",
                "Vui lòng nhập nội dung tin nhắn hoặc đính kèm ảnh chụp màn hình cần kiểm tra.");
        }

        // Prevent concurrent duplicate submits with the same Idempotency-Key before any AI spend or DB insert
        using var singleFlight = quotaGuard.AcquireProtectSubmitSingleFlight(workspaceId, reporterSubjectId, idempotencyKey);

        var existingReport = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.WorkspaceId == workspaceId &&
                r.ReporterSubjectId == reporterSubjectId &&
                r.IdempotencyKey == idempotencyKey, ct);

        if (existingReport is not null)
        {
            if (existingReport.Status == DomainStates.Report.Analyzed)
            {
                return await GetReportDetailAsync(existingReport.Id, ct);
            }

            return await AnalyzeReportAsync(existingReport.Id, ct);
        }

        // Text-only path: reuse standard SubmitReportAsync + AnalyzeReportAsync identically
        if (imageFile is null)
        {
            var (created, _) = await SubmitReportAsync(new SubmitReportRequest(rawText), idempotencyKey, ct);
            return await AnalyzeReportAsync(created.ReportId, ct);
        }

        // Validate & redact user-provided text BEFORE image decode or external AI spend
        RedactionResult? userRedaction = null;
        if (hasUserText)
        {
            userRedaction = redactionService.ValidateAndRedact(rawText, maxReportLen);
            if (userRedaction.IsRejectedSensitive)
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    userRedaction.RejectionCode ?? "INVALID_REPORT_INPUT",
                    "Nội dung văn bản không hợp lệ hoặc chứa dữ liệu nhạy cảm",
                    userRedaction.RejectionMessage ?? "Vui lòng kiểm tra lại nội dung trước khi gửi.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var dailyCount = await db.Reports.CountAsync(
            r => r.WorkspaceId == workspaceId && r.CreatedAt >= now.AddHours(-24),
            ct);
        if (dailyCount >= _demoOpts.MaxReportsPerDay)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "WORKSPACE_DAILY_REPORT_LIMIT",
                "Đạt giới hạn báo cáo trong ngày",
                $"Workspace demo chỉ cho phép tối đa {_demoOpts.MaxReportsPerDay} báo cáo trong 24 giờ.");
        }

        var rawBytes = new byte[imageFile.Length];
        byte[]? cleanBytesToZero = null;
        var swTotal = Stopwatch.StartNew();

        try
        {
            await using (var readStream = imageFile.OpenReadStream())
            {
                var totalRead = 0;
                while (totalRead < rawBytes.Length)
                {
                    var read = await readStream.ReadAsync(rawBytes.AsMemory(totalRead), ct);
                    if (read == 0) break;
                    totalRead += read;
                }
                if (totalRead != rawBytes.Length)
                {
                    rawBytes = rawBytes[..totalRead];
                }
            }

            // Decode, verify complete pixel payload, dimensions, magic bytes & strip EXIF/XMP/ICC in bounded RAM BEFORE AI quota spend
            var clean = await inputValidation.ValidateAndStripMetadataAsync(rawBytes, imageFile.ContentType, ct);
            cleanBytesToZero = clean.CleanBytes;

            await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
            using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

            // Step 1: Native Multimodal Chat Structured Extraction (single Chat API call with sanitized image + redacted user text; NO separate Vision OCR call)
            var multimodalInput = new MultimodalExtractionInput(
                userRedaction?.RedactedText,
                new MultimodalImageAttachment(clean.CleanBytes, clean.MimeType, clean.Width, clean.Height));

            ExtractionAiResult extractionRaw;
            try
            {
                extractionRaw = await extractionService.ExtractMultimodalAsync(multimodalInput, ct);
            }
            finally
            {
                // Wipe raw clean image bytes from RAM immediately after extraction call finishes
                Array.Clear(clean.CleanBytes);
                cleanBytesToZero = null;
            }

            // Verify workspace generation immediately after external AI call (prevent stale work across reset)
            var liveWs = await db.Workspaces.AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == workspaceId, ct);
            if (liveWs is null ||
                liveWs.Status != DomainStates.Workspace.Active ||
                liveWs.Generation != initialGeneration)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "WORKSPACE_GENERATION_CHANGED",
                    "Workspace đã được đặt lại trong khi đang phân tích",
                    "Kết quả từ thế hệ workspace cũ đã bị hủy để đảm bảo cách ly dữ liệu.");
            }

            var normalizedObservedImageText = Regex.Replace(
                (extractionRaw.Payload.ObservedImageText ?? string.Empty)
                    .Normalize(NormalizationForm.FormKC)
                    .Replace("\r\n", "\n")
                    .Replace('\r', '\n')
                    .Trim(),
                @"\n{3,}",
                "\n\n");

            if (extractionRaw.Payload.ImageUnreadable == true || string.IsNullOrWhiteSpace(normalizedObservedImageText))
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "IMAGE_UNREADABLE",
                    "Không thể đọc nội dung chữ trong ảnh",
                    "Ảnh mờ, trống hoặc không có văn bản rõ ràng. Vui lòng chọn ảnh chụp rõ nét hơn hoặc nhập văn bản trực tiếp.");
            }

            // Reject prohibited OTP / PIN / password / payment card PAN across full observed image text BEFORE length cap or persistence
            var imageRedaction = redactionService.ValidateAndRedact(normalizedObservedImageText, int.MaxValue);
            if (imageRedaction.IsRejectedSensitive)
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    imageRedaction.RejectionCode ?? "SENSITIVE_SECRET_DETECTED",
                    "Phát hiện dữ liệu nhạy cảm trong nội dung ảnh",
                    imageRedaction.RejectionMessage ?? "Ảnh chứa nội dung giống OTP, mật khẩu hoặc số thẻ thanh toán. Vui lòng chỉ sử dụng ảnh giả lập ẩn danh.");
            }

            var inputModality = userRedaction is not null ? "text_and_image" : "image_only";
            var canonicalRedactedText = userRedaction is not null
                ? $"{UserContextMarker}\n{userRedaction.RedactedText}\n\n{ImageContentMarker}\n{imageRedaction.RedactedText}"
                : $"{ImageContentMarker}\n{imageRedaction.RedactedText}";

            if (canonicalRedactedText.Length > maxReportLen)
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "TEXT_TOO_LONG",
                    "Nội dung kết hợp vượt giới hạn độ dài",
                    $"Tổng độ dài mô tả và văn bản đọc từ ảnh ({canonicalRedactedText.Length:N0} ký tự) vượt giới hạn {maxReportLen:N0} ký tự. Vui lòng cắt gọn ảnh hoặc rút ngắn ghi chú để tránh mất thông tin quan trọng.");
            }

            var mergedPlaceholders = new Dictionary<string, int>(StringComparer.Ordinal);
            if (userRedaction is not null)
            {
                foreach (var kv in userRedaction.PlaceholderCounts)
                {
                    mergedPlaceholders[kv.Key] = mergedPlaceholders.GetValueOrDefault(kv.Key) + kv.Value;
                }
            }
            foreach (var kv in imageRedaction.PlaceholderCounts)
            {
                mergedPlaceholders[kv.Key] = mergedPlaceholders.GetValueOrDefault(kv.Key) + kv.Value;
            }

            // Step 2: Strict Grounding Validation & Multimodal Provenance Separation (NEVER equate visualObservations with textual quotes!)
            var validatedExtraction = ValidateAndGroundMultimodalExtraction(
                canonicalRedactedText,
                userRedaction?.RedactedText,
                imageRedaction.RedactedText,
                inputModality,
                extractionRaw.Payload);

            var verifiedEntities = redactionService.ExtractVerifiedDemoIdentifiers(
                canonicalRedactedText,
                workspaceId,
                _secOpts.EntityHmacSecret);

            // Step 3: Preserve ScamGraph Knowledge Pipeline — Deterministic Descriptor (desc-v1) -> Gemini Embedding -> Approved Pattern Card Retrieval
            var descriptor = DescriptorBuilder.BuildReportDescriptor(validatedExtraction);
            var embeddingResult = await embeddingService.EmbedAsync(descriptor, ct);
            var patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                workspaceId,
                embeddingResult.Model,
                _aiOpts.DescriptorVersion,
                embeddingResult.Vector,
                _aiOpts.TopK,
                _aiOpts.MinimumSimilarity,
                ct);
            var observedRetrievalStatus = patternHits.Count > 0
                ? DomainStates.RetrievalStatus.Matched
                : DomainStates.RetrievalStatus.NoMatch;
            var retrievedContexts = BuildRetrievedCardContexts(patternHits);

            // Step 4: Risk Assessment after RAG retrieval (text + structured extraction ONLY — never sends raw image a second time!)
            var assessmentRaw = await assessmentService.AssessAsync(
                new AssessmentAiInput(canonicalRedactedText, validatedExtraction, retrievedContexts),
                ct);

            var validatedAssessment = ValidateAssessmentOutput(
                canonicalRedactedText,
                assessmentRaw.Payload,
                retrievedContexts,
                validatedExtraction);

            // R12: If any retrieved active card was revoked or superseded during inference, rerun retrieval + assessment ONCE
            if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
            {
                patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                    workspaceId,
                    embeddingResult.Model,
                    _aiOpts.DescriptorVersion,
                    embeddingResult.Vector,
                    _aiOpts.TopK,
                    _aiOpts.MinimumSimilarity,
                    ct);
                observedRetrievalStatus = patternHits.Count > 0
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch;
                retrievedContexts = BuildRetrievedCardContexts(patternHits);

                assessmentRaw = await assessmentService.AssessAsync(
                    new AssessmentAiInput(canonicalRedactedText, validatedExtraction, retrievedContexts),
                    ct);
                validatedAssessment = ValidateAssessmentOutput(
                    canonicalRedactedText,
                    assessmentRaw.Payload,
                    retrievedContexts,
                    validatedExtraction);
            }

            swTotal.Stop();

            // Step 5: Open DB transaction ONLY AFTER all external AI calls succeed — lock workspace, verify generation & active cards, commit atomically
            var canonicalRawForFingerprint = hasUserText
                ? $"{rawText.Trim()}\n{normalizedObservedImageText}"
                : normalizedObservedImageText;
            var contentFingerprint = redactionService.ComputeExactContentFingerprint(
                canonicalRawForFingerprint,
                workspaceId,
                _secOpts.EntityHmacSecret);

            Guid committedReportId;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await WorkspaceLockHelper.LockActiveWorkspaceAsync(
                    db,
                    workspaceId,
                    initialGeneration,
                    ct,
                    "Workspace đã được đặt lại trong khi đang phân tích",
                    "Kết quả từ thế hệ workspace cũ đã bị hủy để đảm bảo cách ly dữ liệu.");

                if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
                {
                    throw new ApiProblemException(
                        StatusCodes.Status409Conflict,
                        "STALE_PATTERN_VERSION_DURING_COMMIT",
                        "Tri thức Pattern Card vừa thay đổi trạng thái",
                        "Một Pattern Card được truy xuất vừa bị thu hồi hoặc thay thế đồng thời. Vui lòng chạy phân tích lại.");
                }

                var duplicateInTx = await db.Reports.AsNoTracking()
                    .FirstOrDefaultAsync(r =>
                        r.WorkspaceId == workspaceId &&
                        r.ReporterSubjectId == reporterSubjectId &&
                        r.IdempotencyKey == idempotencyKey, ct);

                if (duplicateInTx is not null)
                {
                    await tx.RollbackAsync(ct);
                    return await GetReportDetailAsync(duplicateInTx.Id, ct);
                }

                var committedAt = DateTimeOffset.UtcNow;
                var report = new ReportEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    ReporterSubjectId = reporterSubjectId,
                    IdempotencyKey = idempotencyKey,
                    SourceTextRedacted = canonicalRedactedText,
                    ContentFingerprint = contentFingerprint,
                    RedactionSummaryJson = JsonSerializer.Serialize(mergedPlaceholders, JsonOpts),
                    Status = DomainStates.Report.Analyzed,
                    CreatedAt = committedAt,
                    UpdatedAt = committedAt
                };
                committedReportId = report.Id;

                var storedAssessment = new StoredAssessmentRecord(
                    validatedAssessment.RiskLevel,
                    validatedAssessment.Summary,
                    validatedAssessment.MatchedIndicators,
                    validatedAssessment.ExclusionChecks,
                    validatedAssessment.Unknowns,
                    validatedAssessment.Advice,
                    validatedExtraction.VisualObservations,
                    validatedExtraction.InputModality,
                    validatedExtraction.ImagePartialRead);

                var analysis = new AnalysisEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    ReportId = report.Id,
                    AttemptNo = 1,
                    InFlight = false,
                    SchemaVersion = "1",
                    PromptVersion = _aiOpts.PromptVersion,
                    ExtractionJson = JsonSerializer.Serialize(validatedExtraction, JsonOpts),
                    DescriptorText = descriptor,
                    RiskLevel = validatedAssessment.RiskLevel,
                    AssessmentJson = JsonSerializer.Serialize(storedAssessment, JsonOpts),
                    LlmModel = assessmentRaw.Model,
                    EmbeddingModel = embeddingResult.Model,
                    RetrievalStatus = observedRetrievalStatus,
                    PromptTokens = SumNullable(extractionRaw.PromptTokens, embeddingResult.PromptTokens, assessmentRaw.PromptTokens),
                    CompletionTokens = SumNullable(extractionRaw.CompletionTokens, assessmentRaw.CompletionTokens),
                    DurationMs = swTotal.ElapsedMilliseconds,
                    StartedAt = now,
                    CompletedAt = committedAt
                };

                db.Reports.Add(report);
                db.Analyses.Add(analysis);

                var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
                db.ReportVectors.Add(new ReportVectorEntity
                {
                    WorkspaceId = workspaceId,
                    AnalysisId = analysis.Id,
                    ReportId = report.Id,
                    IsLatestForReport = true,
                    Model = embeddingResult.Model,
                    Dimension = embeddingResult.Vector.Length,
                    Embedding = isPg ? new Vector(embeddingResult.Vector) : null,
                    EmbeddingFallbackJson = JsonSerializer.Serialize(embeddingResult.Vector),
                    DescriptorVersion = _aiOpts.DescriptorVersion,
                    CreatedAt = committedAt
                });

                var entityRecords = new List<ExtractedEntityRecord>();
                foreach (var match in verifiedEntities)
                {
                    var entityRec = new ExtractedEntityRecord
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = workspaceId,
                        AnalysisId = analysis.Id,
                        ReportId = report.Id,
                        Kind = match.Kind,
                        DisplayMasked = match.DisplayMasked,
                        NormalizedKeyHmac = match.NormalizedKeyHmac,
                        SourceSpanStart = match.SpanStart,
                        SourceSpanLength = match.SpanLength,
                        Verified = true,
                        IsGenericExcluded = match.IsGenericExcluded
                    };
                    entityRecords.Add(entityRec);
                    db.Entities.Add(entityRec);
                }

                await CreateCandidateEvidenceLinksAsync(workspaceId, report.Id, entityRecords, ct);

                for (var i = 0; i < retrievedContexts.Count; i++)
                {
                    var rc = retrievedContexts[i];
                    var citedClaim = validatedAssessment.CitedCards.FirstOrDefault(c => c.Card.VersionId == rc.VersionId);
                    var snapshot = new StoredCitationSnapshot(
                        rc.PatternCode,
                        rc.Content.Title,
                        rc.VersionNo,
                        citedClaim?.MatchReason ?? "Ứng viên ngữ nghĩa trong top-K.",
                        rc.Content.PreventionAdvice);

                    db.AnalysisPatternRefs.Add(new AnalysisPatternRefEntity
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = workspaceId,
                        AnalysisId = analysis.Id,
                        PatternId = rc.PatternId,
                        VersionId = rc.VersionId,
                        VersionNo = rc.VersionNo,
                        Rank = i + 1,
                        Similarity = rc.Similarity,
                        Cited = citedClaim is not null,
                        SnapshotJson = JsonSerializer.Serialize(snapshot, JsonOpts)
                    });
                }

                db.AuditEvents.Add(new AuditEventEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    ActorSessionId = sessionContext.SessionId,
                    ActorRole = sessionContext.Role,
                    Action = "report_submitted_multimodal",
                    TargetType = "report",
                    TargetId = report.Id,
                    CreatedAt = committedAt
                });

                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }

            return await GetReportDetailAsync(committedReportId, ct);
        }
        finally
        {
            Array.Clear(rawBytes);
            if (cleanBytesToZero is not null)
            {
                Array.Clear(cleanBytesToZero);
            }
        }
    }

    public async Task<object> AnalyzeReportAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;
        var isAnalyst = sessionContext.Role == DomainStates.Role.Analyst;

        var report = await db.Reports
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);

        if (report is null || (!isAnalyst && report.ReporterSubjectId != sessionContext.ReporterSubjectId))
        {
            throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại hoặc không thuộc quyền truy cập của bạn.");
        }

        // Recover stale in-flight attempts if any exceeded 2x provider timeout
        var staleThreshold = DateTimeOffset.UtcNow.AddSeconds(-Math.Max(30, _aiOpts.TimeoutSeconds * 2 + 10));
        var activeInFlight = await db.Analyses
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.ReportId == reportId && a.InFlight, ct);

        if (activeInFlight is not null)
        {
            if (activeInFlight.StartedAt < staleThreshold)
            {
                activeInFlight.InFlight = false;
                activeInFlight.ErrorCode = "STALE_ATTEMPT_RECOVERED";
                activeInFlight.ErrorMessage = "Lượt phân tích trước bị gián đoạn quá thời gian cho phép.";
                activeInFlight.CompletedAt = DateTimeOffset.UtcNow;
                report.Status = DomainStates.Report.Failed;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "ANALYSIS_ALREADY_IN_FLIGHT",
                    "Đang có lượt phân tích chạy cho báo cáo này",
                    "Vui lòng đợi lượt phân tích hiện tại hoàn tất.");
            }
        }

        await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
        using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

        var prevMaxAttempt = await db.Analyses
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .Select(a => (int?)a.AttemptNo)
            .MaxAsync(ct) ?? 0;

        var startedAt = DateTimeOffset.UtcNow;
        var attempt = new AnalysisEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ReportId = reportId,
            AttemptNo = prevMaxAttempt + 1,
            InFlight = true,
            SchemaVersion = "1",
            PromptVersion = _aiOpts.PromptVersion,
            RetrievalStatus = DomainStates.RetrievalStatus.NotStarted,
            StartedAt = startedAt
        };

        report.Status = DomainStates.Report.Analyzing;
        report.UpdatedAt = startedAt;
        db.Analyses.Add(attempt);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ApiProblemException(409, "ANALYSIS_ALREADY_IN_FLIGHT", "Đang phân tích", "Một yêu cầu phân tích song song khác vừa được khởi tạo.");
        }

        var swTotal = Stopwatch.StartNew();
        var sourceText = report.SourceTextRedacted;
        var observedRetrievalStatus = DomainStates.RetrievalStatus.NotStarted;

        try
        {
            // Step 1: Structured Extraction & Source Quote Grounding (outside DB transaction)
            var extractionRaw = await extractionService.ExtractAsync(sourceText, ct);
            var validatedExtraction = ValidateAndGroundExtraction(sourceText, extractionRaw.Payload);
            var verifiedEntities = redactionService.ExtractVerifiedDemoIdentifiers(
                sourceText,
                workspaceId,
                _secOpts.EntityHmacSecret);

            // Step 2: Deterministic Descriptor & Embedding
            var descriptor = DescriptorBuilder.BuildReportDescriptor(validatedExtraction);
            EmbeddingAiResult? embeddingResult = null;
            IReadOnlyList<PatternVectorHit> patternHits = [];

            try
            {
                embeddingResult = await embeddingService.EmbedAsync(descriptor, ct);
                patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                    workspaceId,
                    embeddingResult.Model,
                    _aiOpts.DescriptorVersion,
                    embeddingResult.Vector,
                    _aiOpts.TopK,
                    _aiOpts.MinimumSimilarity,
                    ct);
                observedRetrievalStatus = patternHits.Count > 0
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch;
            }
            catch (ApiProblemException)
            {
                observedRetrievalStatus = DomainStates.RetrievalStatus.Unavailable;
                throw;
            }

            // Build retrieved context for RAG Assessment
            var retrievedContexts = BuildRetrievedCardContexts(patternHits);

            // Step 3: RAG Assessment & Strict Citation / Quote Verification
            var assessmentRaw = await assessmentService.AssessAsync(
                new AssessmentAiInput(sourceText, validatedExtraction, retrievedContexts),
                ct);

            var validatedAssessment = ValidateAssessmentOutput(
                sourceText,
                assessmentRaw.Payload,
                retrievedContexts);

            // R12 / IMPLEMENT.md §7.3: If any retrieved active card was revoked or superseded during inference,
            // rerun retrieval + assessment ONCE against the fresh active knowledge base.
            if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
            {
                patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                    workspaceId,
                    embeddingResult.Model,
                    _aiOpts.DescriptorVersion,
                    embeddingResult.Vector,
                    _aiOpts.TopK,
                    _aiOpts.MinimumSimilarity,
                    ct);
                observedRetrievalStatus = patternHits.Count > 0
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch;
                retrievedContexts = BuildRetrievedCardContexts(patternHits);

                assessmentRaw = await assessmentService.AssessAsync(
                    new AssessmentAiInput(sourceText, validatedExtraction, retrievedContexts),
                    ct);
                validatedAssessment = ValidateAssessmentOutput(
                    sourceText,
                    assessmentRaw.Payload,
                    retrievedContexts);
            }

            swTotal.Stop();

            // Step 4: Lock active workspace first, verify generation, active card validity & attempt ownership, then commit atomically
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            await WorkspaceLockHelper.LockActiveWorkspaceAsync(
                db,
                workspaceId,
                initialGeneration,
                ct,
                "Workspace đã được đặt lại trong khi đang phân tích",
                "Kết quả từ thế hệ workspace cũ đã bị hủy để đảm bảo cách ly dữ liệu.");

            if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "STALE_PATTERN_VERSION_DURING_COMMIT",
                    "Tri thức Pattern Card vừa thay đổi trạng thái",
                    "Một Pattern Card được truy xuất vừa bị thu hồi hoặc thay thế đồng thời. Vui lòng chạy phân tích lại.");
            }

            var trackedReport = await db.Reports.FirstAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);
            var trackedAttempt = await db.Analyses.FirstAsync(a => a.WorkspaceId == workspaceId && a.Id == attempt.Id, ct);

            // R13: Never allow a recovered/cancelled stale attempt to overwrite a newer attempt
            var latestAttemptNo = await db.Analyses
                .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
                .MaxAsync(a => a.AttemptNo, ct);
            if (!trackedAttempt.InFlight || trackedAttempt.AttemptNo != latestAttemptNo)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "STALE_ATTEMPT_SUPERSEDED",
                    "Lượt phân tích đã hết hiệu lực",
                    "Lượt phân tích này đã bị thu hồi hoặc thay thế bởi một lượt mới hơn.");
            }

            var storedAssessment = new StoredAssessmentRecord(
                validatedAssessment.RiskLevel,
                validatedAssessment.Summary,
                validatedAssessment.MatchedIndicators,
                validatedAssessment.ExclusionChecks,
                validatedAssessment.Unknowns,
                validatedAssessment.Advice);

            trackedAttempt.InFlight = false;
            trackedAttempt.ExtractionJson = JsonSerializer.Serialize(validatedExtraction, JsonOpts);
            trackedAttempt.DescriptorText = descriptor;
            trackedAttempt.RiskLevel = validatedAssessment.RiskLevel;
            trackedAttempt.AssessmentJson = JsonSerializer.Serialize(storedAssessment, JsonOpts);
            trackedAttempt.LlmModel = assessmentRaw.Model;
            trackedAttempt.EmbeddingModel = embeddingResult.Model;
            trackedAttempt.RetrievalStatus = observedRetrievalStatus;
            trackedAttempt.PromptTokens = SumNullable(extractionRaw.PromptTokens, embeddingResult.PromptTokens, assessmentRaw.PromptTokens);
            trackedAttempt.CompletionTokens = SumNullable(extractionRaw.CompletionTokens, assessmentRaw.CompletionTokens);
            trackedAttempt.DurationMs = swTotal.ElapsedMilliseconds;
            trackedAttempt.CompletedAt = DateTimeOffset.UtcNow;

            var oldVectors = await db.ReportVectors
                .Where(rv => rv.WorkspaceId == workspaceId && rv.ReportId == reportId && rv.IsLatestForReport)
                .ToListAsync(ct);
            foreach (var ov in oldVectors) ov.IsLatestForReport = false;

            var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
            db.ReportVectors.Add(new ReportVectorEntity
            {
                WorkspaceId = workspaceId,
                AnalysisId = trackedAttempt.Id,
                ReportId = reportId,
                IsLatestForReport = true,
                Model = embeddingResult.Model,
                Dimension = embeddingResult.Vector.Length,
                Embedding = isPg ? new Vector(embeddingResult.Vector) : null,
                EmbeddingFallbackJson = JsonSerializer.Serialize(embeddingResult.Vector),
                DescriptorVersion = _aiOpts.DescriptorVersion,
                CreatedAt = DateTimeOffset.UtcNow
            });

            // Persist verified entities & deduplicated candidate evidence links (independent of semantic similarity!)
            var entityRecords = new List<ExtractedEntityRecord>();
            foreach (var match in verifiedEntities)
            {
                var entityRec = new ExtractedEntityRecord
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    AnalysisId = trackedAttempt.Id,
                    ReportId = reportId,
                    Kind = match.Kind,
                    DisplayMasked = match.DisplayMasked,
                    NormalizedKeyHmac = match.NormalizedKeyHmac,
                    SourceSpanStart = match.SpanStart,
                    SourceSpanLength = match.SpanLength,
                    Verified = true,
                    IsGenericExcluded = match.IsGenericExcluded
                };
                entityRecords.Add(entityRec);
                db.Entities.Add(entityRec);
            }

            await CreateCandidateEvidenceLinksAsync(workspaceId, reportId, entityRecords, ct);

            // Persist candidate & cited Pattern Card references with immutable historical snapshot
            for (var i = 0; i < retrievedContexts.Count; i++)
            {
                var rc = retrievedContexts[i];
                var citedClaim = validatedAssessment.CitedCards.FirstOrDefault(c => c.Card.VersionId == rc.VersionId);
                var snapshot = new StoredCitationSnapshot(
                    rc.PatternCode,
                    rc.Content.Title,
                    rc.VersionNo,
                    citedClaim?.MatchReason ?? "Ứng viên ngữ nghĩa trong top-K.",
                    rc.Content.PreventionAdvice);

                db.AnalysisPatternRefs.Add(new AnalysisPatternRefEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    AnalysisId = trackedAttempt.Id,
                    PatternId = rc.PatternId,
                    VersionId = rc.VersionId,
                    VersionNo = rc.VersionNo,
                    Rank = i + 1,
                    Similarity = rc.Similarity,
                    Cited = citedClaim is not null,
                    SnapshotJson = JsonSerializer.Serialize(snapshot, JsonOpts)
                });
            }

            trackedReport.Status = DomainStates.Report.Analyzed;
            trackedReport.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // R13: Clean up cancelled in-flight attempt immediately so report is never left orphaned in 'analyzing'
            await CleanupFailedOrCancelledAttemptAsync(
                workspaceId,
                initialGeneration,
                reportId,
                attempt.Id,
                observedRetrievalStatus,
                "ANALYSIS_CANCELLED",
                "Yêu cầu phân tích đã bị hủy bởi phía gọi; có thể chạy phân tích lại.");
            throw;
        }
        catch (Exception ex)
        {
            var errCode = ex is ApiProblemException ape ? ape.ErrorCode : "ANALYSIS_FAILED";
            var errMsg = ex is ApiProblemException apeMsg
                ? apeMsg.Detail
                : "Phân tích AI không thành công. Không trả kết luận an toàn giả; bạn có thể thử lại.";

            await CleanupFailedOrCancelledAttemptAsync(
                workspaceId,
                initialGeneration,
                reportId,
                attempt.Id,
                observedRetrievalStatus,
                errCode,
                errMsg);

            if (ex is ApiProblemException) throw;
            throw new ApiProblemException(
                StatusCodes.Status503ServiceUnavailable,
                "ANALYSIS_EXECUTION_FAILED",
                "Phân tích báo cáo thất bại",
                "Không thể hoàn tất phân tích AI cho báo cáo này. Trạng thái đã được ghi nhận là failed để thử lại.");
        }

        return await GetReportDetailAsync(reportId, ct);
    }

    public async Task<PagedResponse<ReportListItemDto>> ListReportsAsync(
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == sessionContext.WorkspaceId);

        if (sessionContext.Role != DomainStates.Role.Analyst)
        {
            query = query.Where(r => r.ReporterSubjectId == sessionContext.ReporterSubjectId);
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var normStatus = statusFilter.Trim().ToLowerInvariant();
            query = query.Where(r => r.Status == normStatus);
        }

        var total = await query.CountAsync(ct);
        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var reportIds = reports.Select(r => r.Id).ToList();
        var latestAnalyses = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == sessionContext.WorkspaceId && reportIds.Contains(a.ReportId) && !a.InFlight && a.RiskLevel != null)
            .ToListAsync(ct);

        var latestByReport = latestAnalyses
            .GroupBy(a => a.ReportId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.AttemptNo).First());

        var items = reports.Select(r =>
        {
            latestByReport.TryGetValue(r.Id, out var latest);
            string? suspectedType = null;
            if (latest?.ExtractionJson is not null)
            {
                var ext = JsonSerializer.Deserialize<ExtractionSchemaDto>(latest.ExtractionJson, JsonOpts);
                suspectedType = ext?.SuspectedType;
            }

            var preview = r.SourceTextRedacted.Length <= 140
                ? r.SourceTextRedacted
                : r.SourceTextRedacted[..140] + "…";

            return new ReportListItemDto(
                r.Id,
                r.Status,
                preview,
                latest?.RiskLevel,
                suspectedType,
                latest?.RetrievalStatus,
                r.CreatedAt);
        }).ToList();

        return new PagedResponse<ReportListItemDto>(items, page, pageSize, total);
    }

    public async Task<object> GetReportDetailAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();
        var workspaceId = sessionContext.WorkspaceId;
        var isAnalyst = sessionContext.Role == DomainStates.Role.Analyst;

        var report = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);

        if (report is null || (!isAnalyst && report.ReporterSubjectId != sessionContext.ReporterSubjectId))
        {
            throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại hoặc không thuộc quyền truy cập.");
        }

        var attempts = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .OrderByDescending(a => a.AttemptNo)
            .ToListAsync(ct);

        var latestAttempt = attempts.FirstOrDefault();
        var latestCompleted = attempts.FirstOrDefault(a => !a.InFlight && a.AssessmentJson != null);

        StoredAssessmentRecord? storedAssessment = null;
        ExtractionSchemaDto? extraction = null;
        List<AnalysisPatternRefEntity> patternRefs = [];
        Dictionary<Guid, PatternCardEntity> cardStatusLookup = [];

        if (latestCompleted is not null)
        {
            storedAssessment = JsonSerializer.Deserialize<StoredAssessmentRecord>(latestCompleted.AssessmentJson!, JsonOpts);
            if (latestCompleted.ExtractionJson is not null)
            {
                extraction = JsonSerializer.Deserialize<ExtractionSchemaDto>(latestCompleted.ExtractionJson, JsonOpts);
            }

            patternRefs = await db.AnalysisPatternRefs.AsNoTracking()
                .Where(p => p.WorkspaceId == workspaceId && p.AnalysisId == latestCompleted.Id && p.Cited)
                .OrderBy(p => p.Rank)
                .ToListAsync(ct);

            var cardIds = patternRefs.Select(p => p.PatternId).Distinct().ToList();
            if (cardIds.Count > 0)
            {
                cardStatusLookup = await db.PatternCards.AsNoTracking()
                    .Where(c => c.WorkspaceId == workspaceId && cardIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, ct);
            }
        }

        if (!isAnalyst)
        {
            ReporterAssessmentDto? repAssessment = null;
            if (latestCompleted is not null && storedAssessment is not null)
            {
                var pubCitations = patternRefs.Select(pr =>
                {
                    var snap = JsonSerializer.Deserialize<StoredCitationSnapshot>(pr.SnapshotJson, JsonOpts)!;
                    var cardState = ResolveHistoricalCardState(cardStatusLookup, pr.PatternId, pr.VersionId);
                    return new PatternCitationPublicDto(
                        snap.PatternCode,
                        snap.Title,
                        pr.VersionNo,
                        cardState,
                        snap.MatchReason,
                        snap.PreventionAdvice);
                }).ToList();

                repAssessment = new ReporterAssessmentDto(
                    storedAssessment.RiskLevel,
                    storedAssessment.Summary,
                    storedAssessment.MatchedIndicators,
                    storedAssessment.ExclusionChecks,
                    storedAssessment.Unknowns,
                    latestCompleted.RetrievalStatus,
                    pubCitations,
                    storedAssessment.Advice,
                    storedAssessment.VisualObservations,
                    storedAssessment.InputModality,
                    storedAssessment.ImagePartialRead);
            }

            return new ReporterReportDetailResponse(
                report.Id,
                report.Status,
                report.SourceTextRedacted,
                report.CreatedAt,
                latestAttempt?.ErrorCode,
                latestAttempt?.ErrorMessage,
                repAssessment);
        }

        var entities = latestCompleted is null
            ? []
            : await db.Entities.AsNoTracking()
                .Where(e => e.WorkspaceId == workspaceId && e.AnalysisId == latestCompleted.Id)
                .OrderBy(e => e.SourceSpanStart)
                .Select(e => new VerifiedEntityDto(
                    e.Id,
                    e.Kind,
                    e.DisplayMasked,
                    e.SourceSpanStart,
                    e.SourceSpanLength,
                    e.IsGenericExcluded))
                .ToListAsync(ct);

        AnalystAssessmentDto? analystAssessment = null;
        if (latestCompleted is not null && storedAssessment is not null)
        {
            var citations = patternRefs.Select(pr =>
            {
                var snap = JsonSerializer.Deserialize<StoredCitationSnapshot>(pr.SnapshotJson, JsonOpts)!;
                var cardState = ResolveHistoricalCardState(cardStatusLookup, pr.PatternId, pr.VersionId);
                return new PatternCitationAnalystDto(
                    pr.PatternId,
                    pr.VersionId,
                    snap.PatternCode,
                    snap.Title,
                    pr.VersionNo,
                    Math.Round(pr.Similarity, 3),
                    cardState,
                    snap.MatchReason,
                    snap.PreventionAdvice);
            }).ToList();

            analystAssessment = new AnalystAssessmentDto(
                latestCompleted.Id,
                latestCompleted.AttemptNo,
                storedAssessment.RiskLevel,
                storedAssessment.Summary,
                storedAssessment.MatchedIndicators,
                storedAssessment.ExclusionChecks,
                storedAssessment.Unknowns,
                latestCompleted.RetrievalStatus,
                citations,
                storedAssessment.Advice,
                latestCompleted.LlmModel,
                latestCompleted.EmbeddingModel,
                latestCompleted.DurationMs,
                latestCompleted.CompletedAt ?? latestCompleted.StartedAt,
                storedAssessment.VisualObservations,
                storedAssessment.InputModality,
                storedAssessment.ImagePartialRead);
        }

        var placeholders = JsonSerializer.Deserialize<Dictionary<string, int>>(report.RedactionSummaryJson, JsonOpts) ?? [];
        return new AnalystReportDetailResponse(
            report.Id,
            report.Status,
            report.SourceTextRedacted,
            placeholders,
            report.CreatedAt,
            latestAttempt?.ErrorCode,
            latestAttempt?.ErrorMessage,
            extraction,
            entities,
            analystAssessment);
    }

    internal static ExtractionSchemaDto ValidateAndGroundExtraction(string sourceText, ExtractionAiPayload raw)
    {
        var suspectedType = DomainStates.SuspectedType.All.Contains(raw.SuspectedType)
            ? raw.SuspectedType
            : DomainStates.SuspectedType.Unknown;

        var groundedIndicators = new List<IndicatorEvidenceDto>();
        foreach (var ind in (raw.Indicators ?? []).Take(10))
        {
            var safeKind = SanitizeAndRedactAiText(ind.Kind, 64);
            if (string.IsNullOrWhiteSpace(safeKind)) continue;
            var span = RedactionAndEntityService.ResolveUniqueQuoteSpan(sourceText, ind.Quote);
            if (span is { } validSpan)
            {
                groundedIndicators.Add(new IndicatorEvidenceDto(
                    safeKind,
                    sourceText.Substring(validSpan.Start, validSpan.Length),
                    validSpan.Start,
                    validSpan.Length,
                    true));
            }
            // Ungrounded quotes are explicitly discarded from verified evidence per Invariant 5 & T03
        }

        return new ExtractionSchemaDto(
            "1",
            suspectedType,
            SanitizeAndRedactAiText(raw.ClaimedRole, 80),
            SanitizeAndRedactAiText(raw.RequestedAction, 80),
            SanitizeAndRedactAiList(raw.BehaviorSteps, 10, 64),
            groundedIndicators,
            SanitizeAndRedactAiList(raw.Exclusions, 8, 120),
            SanitizeAndRedactAiList(raw.Unknowns, 8, 120));
    }

    internal static ExtractionSchemaDto ValidateAndGroundMultimodalExtraction(
        string canonicalRedactedText,
        string? userRedactedText,
        string imageRedactedText,
        string inputModality,
        ExtractionAiPayload raw)
    {
        var suspectedType = DomainStates.SuspectedType.All.Contains(raw.SuspectedType)
            ? raw.SuspectedType
            : DomainStates.SuspectedType.Unknown;

        var userSectionOffset = -1;
        if (!string.IsNullOrEmpty(userRedactedText))
        {
            var markerIdx = canonicalRedactedText.IndexOf(UserContextMarker, StringComparison.Ordinal);
            if (markerIdx >= 0)
            {
                userSectionOffset = canonicalRedactedText.IndexOf(userRedactedText, markerIdx, StringComparison.Ordinal);
            }
        }

        var imageMarkerIdx = canonicalRedactedText.IndexOf(ImageContentMarker, StringComparison.Ordinal);
        var imageSectionOffset = imageMarkerIdx >= 0
            ? canonicalRedactedText.IndexOf(imageRedactedText, imageMarkerIdx, StringComparison.Ordinal)
            : -1;

        var groundedIndicators = new List<IndicatorEvidenceDto>();
        foreach (var ind in (raw.Indicators ?? []).Take(10))
        {
            var safeKind = SanitizeAndRedactAiText(ind.Kind, 64);
            if (string.IsNullOrWhiteSpace(safeKind) || string.IsNullOrWhiteSpace(ind.Quote)) continue;

            (int Start, int Length)? resolvedSpan = null;
            string? resolvedSource = null;

            if (string.Equals(ind.Source, "user_text", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(userRedactedText) &&
                userSectionOffset >= 0)
            {
                var local = RedactionAndEntityService.ResolveUniqueQuoteSpan(userRedactedText, ind.Quote);
                if (local is { } span)
                {
                    resolvedSpan = (userSectionOffset + span.Start, span.Length);
                    resolvedSource = "user_text";
                }
            }
            else if (string.Equals(ind.Source, "image_text", StringComparison.OrdinalIgnoreCase) &&
                     imageSectionOffset >= 0)
            {
                var local = RedactionAndEntityService.ResolveUniqueQuoteSpan(imageRedactedText, ind.Quote);
                if (local is { } span)
                {
                    resolvedSpan = (imageSectionOffset + span.Start, span.Length);
                    resolvedSource = "image_text";
                }
            }

            // Deterministic fallback when model omitted or swapped source label: prefer image section or user section uniquely
            if (resolvedSpan is null)
            {
                var wholeSpan = RedactionAndEntityService.ResolveUniqueQuoteSpan(canonicalRedactedText, ind.Quote);
                if (wholeSpan is { } span)
                {
                    resolvedSpan = span;
                    resolvedSource = imageMarkerIdx >= 0 && span.Start >= imageMarkerIdx ? "image_text" : "user_text";
                }
                else if (imageSectionOffset >= 0)
                {
                    var localImg = RedactionAndEntityService.ResolveUniqueQuoteSpan(imageRedactedText, ind.Quote);
                    if (localImg is { } imgSpan)
                    {
                        resolvedSpan = (imageSectionOffset + imgSpan.Start, imgSpan.Length);
                        resolvedSource = "image_text";
                    }
                }
            }

            if (resolvedSpan is { } validSpan)
            {
                var exactSlice = canonicalRedactedText.Substring(validSpan.Start, validSpan.Length);
                if (groundedIndicators.All(g => !(g.SpanStart == validSpan.Start && g.SpanLength == validSpan.Length && g.Kind == safeKind)))
                {
                    groundedIndicators.Add(new IndicatorEvidenceDto(
                        safeKind,
                        exactSlice,
                        validSpan.Start,
                        validSpan.Length,
                        true,
                        resolvedSource));
                }
            }
        }

        var unknowns = SanitizeAndRedactAiList(raw.Unknowns, 8, 120);
        if (raw.ImagePartialRead == true &&
            !unknowns.Any(u => u.Contains("mờ", StringComparison.OrdinalIgnoreCase) || u.Contains("partial", StringComparison.OrdinalIgnoreCase)))
        {
            if (unknowns.Count < 8)
            {
                unknowns.Add("Một phần văn bản trong ảnh bị mờ hoặc bị cắt khuất; cần tự đối chiếu với ảnh gốc.");
            }
        }

        var visualObservations = SanitizeAndRedactAiList(raw.VisualObservations, 6, 160);

        return new ExtractionSchemaDto(
            "1",
            suspectedType,
            SanitizeAndRedactAiText(raw.ClaimedRole, 80),
            SanitizeAndRedactAiText(raw.RequestedAction, 80),
            SanitizeAndRedactAiList(raw.BehaviorSteps, 10, 64),
            groundedIndicators,
            SanitizeAndRedactAiList(raw.Exclusions, 8, 120),
            unknowns,
            InputModality: inputModality,
            VisualObservations: visualObservations.Count > 0 ? visualObservations : null,
            ImageUnreadable: raw.ImageUnreadable ?? false,
            ImagePartialRead: raw.ImagePartialRead ?? false);
    }

    internal static ValidatedAssessmentBundle ValidateAssessmentOutput(
        string sourceText,
        AssessmentAiPayload raw,
        IReadOnlyList<RetrievedCardContext> retrievedWhitelist,
        ExtractionSchemaDto? extractionContext = null)
    {
        if (!DomainStates.RiskLevel.All.Contains(raw.RiskLevel))
        {
            throw new ApiProblemException(503, "AI_INVALID_RISK_LEVEL", "Nhãn mức rủi ro không hợp lệ", "Mô hình trả về nhãn rủi ro ngoài danh mục cho phép.");
        }

        if (string.IsNullOrWhiteSpace(raw.Summary))
        {
            throw new ApiProblemException(503, "AI_EMPTY_SUMMARY", "Thiếu tóm tắt đánh giá", "Mô hình không cung cấp tóm tắt đánh giá.");
        }

        var whitelistMap = retrievedWhitelist.ToDictionary(c => (c.PatternId, c.VersionNo));
        var validatedCitations = new List<CitedCardClaim>();

        foreach (var claim in raw.CitedPatterns ?? [])
        {
            if (!whitelistMap.TryGetValue((claim.PatternId, claim.VersionNo), out var matchedCard))
            {
                // Invariant 5 & T14: Reject fabricated or non-active card references!
                throw new ApiProblemException(
                    StatusCodes.Status503ServiceUnavailable,
                    "AI_BOGUS_CITATION_REJECTED",
                    "Từ chối trích dẫn Pattern Card không tồn tại",
                    "Mô hình tham chiếu tới một Pattern Card không nằm trong tập tri thức đã duyệt hợp lệ.");
            }

            if (validatedCitations.All(x => x.Card.VersionId != matchedCard.VersionId))
            {
                var safeReason = SanitizeAndRedactAiText(claim.MatchReason, 300) ?? "Tương đồng cấu trúc hành vi đã kiểm chứng.";
                validatedCitations.Add(new CitedCardClaim(matchedCard, safeReason));
            }
        }

        var imageMarkerIdx = sourceText.IndexOf(ImageContentMarker, StringComparison.Ordinal);
        var imageBodyStart = imageMarkerIdx >= 0 ? imageMarkerIdx + ImageContentMarker.Length : -1;
        var imageBodySlice = imageBodyStart >= 0 && imageBodyStart < sourceText.Length
            ? sourceText[imageBodyStart..]
            : null;
        var userMarkerIdx = sourceText.IndexOf(UserContextMarker, StringComparison.Ordinal);
        var userBodyStart = userMarkerIdx >= 0 ? userMarkerIdx + UserContextMarker.Length : -1;
        var userBodySlice = userBodyStart >= 0 && imageMarkerIdx > userBodyStart
            ? sourceText[userBodyStart..imageMarkerIdx]
            : null;

        var verifiedIndicators = new List<IndicatorEvidenceDto>();
        foreach (var ind in (raw.MatchedIndicators ?? []).Take(10))
        {
            var safeKind = SanitizeAndRedactAiText(ind.Kind, 64);
            if (string.IsNullOrWhiteSpace(safeKind)) continue;
            (int Start, int Length)? resolvedSpan = RedactionAndEntityService.ResolveUniqueQuoteSpan(sourceText, ind.Quote);
            string? evidenceSource = null;

            if (resolvedSpan is { } wholeSpan)
            {
                if (imageMarkerIdx >= 0)
                {
                    evidenceSource = wholeSpan.Start >= imageMarkerIdx ? "image_text" : "user_text";
                }
                else if (extractionContext?.InputModality == "text_only")
                {
                    evidenceSource = "user_text";
                }
            }
            else if (imageBodySlice is not null)
            {
                // Handle quotes appearing in both user context and image section by checking section uniqueness
                var imgLocal = RedactionAndEntityService.ResolveUniqueQuoteSpan(imageBodySlice, ind.Quote);
                if (imgLocal is { } imgSpan)
                {
                    resolvedSpan = (imageBodyStart + imgSpan.Start, imgSpan.Length);
                    evidenceSource = "image_text";
                }
                else if (userBodySlice is not null)
                {
                    var usrLocal = RedactionAndEntityService.ResolveUniqueQuoteSpan(userBodySlice, ind.Quote);
                    if (usrLocal is { } usrSpan)
                    {
                        resolvedSpan = (userBodyStart + usrSpan.Start, usrSpan.Length);
                        evidenceSource = "user_text";
                    }
                }
            }

            if (resolvedSpan is { } validSpan)
            {
                verifiedIndicators.Add(new IndicatorEvidenceDto(
                    safeKind,
                    sourceText.Substring(validSpan.Start, validSpan.Length),
                    validSpan.Start,
                    validSpan.Length,
                    true,
                    evidenceSource));
            }
        }

        var advice = SanitizeAndRedactAiList(raw.Advice, 6, 240);
        if (advice.Count == 0)
        {
            advice = ["Xác minh thông tin trực tiếp qua kênh chính thức độc lập trước khi thực hiện giao dịch."];
        }

        var exclusionChecks = (raw.ExclusionChecks ?? [])
            .Take(8)
            .Select(e => new ExclusionCheckDto(
                SanitizeAndRedactAiText(e.Condition, 160) ?? "Điều kiện loại trừ",
                e.Status is "matched" or "not_matched" or "unknown" ? e.Status : "unknown",
                SanitizeAndRedactAiText(e.Rationale, 300) ?? string.Empty))
            .ToList();

        var effectiveRiskLevel = raw.RiskLevel;
        var unknowns = SanitizeAndRedactAiList(raw.Unknowns, 8, 140);

        // Safety invariant: never conclude no_clear_indicators solely because parts of the image were unreadable
        if (extractionContext?.ImagePartialRead == true &&
            effectiveRiskLevel == DomainStates.RiskLevel.NoClearIndicators &&
            exclusionChecks.All(c => c.Status != "matched"))
        {
            effectiveRiskLevel = DomainStates.RiskLevel.InsufficientInformation;
            if (!unknowns.Any(u => u.Contains("mờ", StringComparison.OrdinalIgnoreCase)) && unknowns.Count < 8)
            {
                unknowns.Add("Một phần văn bản trong ảnh không đọc rõ nên chưa đủ cơ sở để kết luận không có dấu hiệu rủi ro.");
            }
        }

        var safeSummary = SanitizeAndRedactAiText(raw.Summary, 600) ?? "Đã hoàn tất phân tích rủi ro.";

        return new ValidatedAssessmentBundle(
            effectiveRiskLevel,
            safeSummary,
            verifiedIndicators,
            exclusionChecks,
            unknowns,
            validatedCitations,
            advice);
    }

    private async Task CreateCandidateEvidenceLinksAsync(
        Guid workspaceId,
        Guid currentReportId,
        List<ExtractedEntityRecord> currentEntities,
        CancellationToken ct)
    {
        var eligible = currentEntities.Where(e => e.Verified && !e.IsGenericExcluded).ToList();
        if (eligible.Count == 0) return;

        var hmacKeys = eligible.Select(e => e.NormalizedKeyHmac).Distinct().ToList();

        // Find latest completed analysis per peer report in the same workspace
        var peerEntities = await (
            from pe in db.Entities.AsNoTracking()
            join r in db.Reports.AsNoTracking() on new { pe.WorkspaceId, Id = pe.ReportId } equals new { r.WorkspaceId, r.Id }
            where pe.WorkspaceId == workspaceId
                  && pe.ReportId != currentReportId
                  && pe.Verified
                  && !pe.IsGenericExcluded
                  && hmacKeys.Contains(pe.NormalizedKeyHmac)
                  && r.Status == DomainStates.Report.Analyzed
            select pe
        ).ToListAsync(ct);

        if (peerEntities.Count == 0) return;

        var existingLinks = await db.EvidenceLinks.AsNoTracking()
            .Where(l => l.WorkspaceId == workspaceId &&
                        (l.LeftReportId == currentReportId || l.RightReportId == currentReportId))
            .Select(l => new { l.LeftReportId, l.RightReportId, l.EntityKind, l.EvidenceKey })
            .ToListAsync(ct);

        var existingSet = existingLinks
            .Select(x => (x.LeftReportId, x.RightReportId, x.EntityKind, x.EvidenceKey))
            .ToHashSet();

        foreach (var curr in eligible)
        {
            var matchingPeers = peerEntities
                .Where(p => p.Kind == curr.Kind && p.NormalizedKeyHmac == curr.NormalizedKeyHmac)
                .GroupBy(p => p.ReportId)
                .Select(g => g.First());

            foreach (var peer in matchingPeers)
            {
                var (leftReport, rightReport) = RedactionAndEntityService.CanonicalPair(currentReportId, peer.ReportId);
                var tupleKey = (leftReport, rightReport, curr.Kind, curr.NormalizedKeyHmac);
                if (!existingSet.Add(tupleKey)) continue;

                var leftEntityId = leftReport == currentReportId ? curr.Id : peer.Id;
                var rightEntityId = rightReport == currentReportId ? curr.Id : peer.Id;

                db.EvidenceLinks.Add(new EvidenceLinkEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    LeftReportId = leftReport,
                    RightReportId = rightReport,
                    EntityKind = curr.Kind,
                    EvidenceKey = curr.NormalizedKeyHmac,
                    DisplayMasked = curr.DisplayMasked,
                    Strength = "shared_identifier",
                    LeftEntityId = leftEntityId,
                    RightEntityId = rightEntityId,
                    State = DomainStates.EvidenceState.Candidate,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }
        }
    }

    private async Task<bool> AreAllRetrievedVersionsStillActiveAsync(
        Guid workspaceId,
        IReadOnlyList<RetrievedCardContext> contexts,
        CancellationToken ct)
    {
        var versionIds = contexts.Select(c => c.VersionId).Distinct().ToList();
        var activeCount = await (
            from v in db.PatternVersions.AsNoTracking()
            join c in db.PatternCards.AsNoTracking() on new { v.WorkspaceId, Id = v.PatternId } equals new { c.WorkspaceId, c.Id }
            where v.WorkspaceId == workspaceId
                  && versionIds.Contains(v.Id)
                  && v.State == DomainStates.VersionState.Approved
                  && c.Status == DomainStates.CardStatus.Active
                  && c.ActiveVersionId == v.Id
            select v.Id
        ).CountAsync(ct);

        return activeCount == versionIds.Count;
    }

    private async Task CleanupFailedOrCancelledAttemptAsync(
        Guid workspaceId,
        int expectedGeneration,
        Guid reportId,
        Guid attemptId,
        string retrievalStatus,
        string errorCode,
        string errorMessage)
    {
        db.ChangeTracker.Clear();
        var ws = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workspaceId, CancellationToken.None);
        if (ws is null || ws.Status != DomainStates.Workspace.Active || ws.Generation != expectedGeneration)
        {
            return;
        }

        var trackedAttempt = await db.Analyses
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.Id == attemptId, CancellationToken.None);
        var trackedReport = await db.Reports
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, CancellationToken.None);

        if (trackedAttempt is null || trackedReport is null) return;

        var latestAttemptNo = await db.Analyses
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .MaxAsync(a => a.AttemptNo, CancellationToken.None);

        if (trackedAttempt.InFlight)
        {
            trackedAttempt.InFlight = false;
            trackedAttempt.RetrievalStatus = retrievalStatus;
            trackedAttempt.ErrorCode = errorCode;
            trackedAttempt.ErrorMessage = TrimBound(errorMessage, 512);
            trackedAttempt.CompletedAt = DateTimeOffset.UtcNow;
        }

        // Only update report status if this attempt is still the latest attempt on the report
        if (trackedAttempt.AttemptNo == latestAttemptNo && trackedReport.Status == DomainStates.Report.Analyzing)
        {
            trackedReport.Status = DomainStates.Report.Failed;
            trackedReport.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static List<RetrievedCardContext> BuildRetrievedCardContexts(IReadOnlyList<PatternVectorHit> hits)
    {
        var list = new List<RetrievedCardContext>();
        foreach (var h in hits)
        {
            var content = JsonSerializer.Deserialize<PatternContentDto>(h.ContentJson, JsonOpts);
            if (content is null) continue;
            list.Add(new RetrievedCardContext(
                h.PatternId,
                h.VersionId,
                h.PatternCode,
                h.VersionNo,
                h.Similarity,
                content));
        }
        return list;
    }

    private static string ResolveHistoricalCardState(
        Dictionary<Guid, PatternCardEntity> lookup,
        Guid patternId,
        Guid citedVersionId)
    {
        if (!lookup.TryGetValue(patternId, out var card)) return "revoked";
        if (card.Status == DomainStates.CardStatus.Revoked) return "revoked";
        if (card.ActiveVersionId == citedVersionId) return "active";
        return "superseded";
    }

    private static readonly RedactionAndEntityService OutputRedactor = new();

    private static string? SanitizeAndRedactAiText(string? input, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var trimmed = input.Trim();
        var redaction = OutputRedactor.ValidateAndRedact(trimmed, int.MaxValue);
        if (redaction.IsRejectedSensitive)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                redaction.RejectionCode ?? "SENSITIVE_SECRET_DETECTED",
                "Phát hiện dữ liệu nhạy cảm trong phản hồi phân tích",
                redaction.RejectionMessage ?? "Nội dung chứa dữ liệu nhạy cảm dạng OTP, mật khẩu hoặc số thẻ thanh toán. Vui lòng chỉ sử dụng dữ liệu giả lập ẩn danh.");
        }
        return TrimBound(redaction.RedactedText, maxLen);
    }

    private static List<string> SanitizeAndRedactAiList(IReadOnlyList<string>? items, int maxItems, int maxLen)
    {
        if (items is null) return [];
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var sanitized = SanitizeAndRedactAiText(item, maxLen);
            if (!string.IsNullOrWhiteSpace(sanitized) && seen.Add(sanitized))
            {
                results.Add(sanitized);
                if (results.Count >= maxItems) break;
            }
        }
        return results;
    }

    private static string? TrimBound(string? input, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var t = input.Trim();
        return t.Length <= maxLen ? t : t[..maxLen];
    }

    private static int? SumNullable(params int?[] values)
    {
        var present = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return present.Count == 0 ? null : present.Sum();
    }

    internal sealed record CitedCardClaim(
        RetrievedCardContext Card,
        string MatchReason);

    internal sealed record ValidatedAssessmentBundle(
        string RiskLevel,
        string Summary,
        IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Unknowns,
        IReadOnlyList<CitedCardClaim> CitedCards,
        IReadOnlyList<string> Advice);

    private sealed record StoredAssessmentRecord(
        string RiskLevel,
        string Summary,
        IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Unknowns,
        IReadOnlyList<string> Advice,
        IReadOnlyList<string>? VisualObservations = null,
        string? InputModality = null,
        bool? ImagePartialRead = null);

    private sealed record StoredCitationSnapshot(
        string PatternCode,
        string Title,
        int VersionNo,
        string MatchReason,
        IReadOnlyList<string> PreventionAdvice);
}
