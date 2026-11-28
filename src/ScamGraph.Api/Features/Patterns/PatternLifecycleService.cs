using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Patterns;

public sealed class PatternLifecycleService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    RedactionAndEntityService redactionService,
    IPatternDraftService draftService,
    IEmbeddingService embeddingService,
    IOptions<AiOptions> aiOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AiOptions _aiOpts = aiOptions.Value;

    // Internal test hook strictly for deterministic real PostgreSQL concurrency verification
    internal Func<Task>? BeforeApproveTransactionForTesting { get; set; }

    public async Task<PatternCardDetailResponse> CreateDraftAsync(CreatePatternDraftRequest request, CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var sourceIds = (request.SourceReportIds ?? []).Distinct().ToList();
        if (sourceIds.Count is < 1 or > 10)
        {
            throw new ApiProblemException(422, "INVALID_SOURCE_REPORTS", "Danh sách báo cáo nguồn không hợp lệ", "Cần chọn từ 1 đến 10 báo cáo đã phân tích để tạo Pattern Card nháp.");
        }

        var prepared = await PrepareDraftInternalAsync(workspaceId, sourceIds, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);

        var persisted = await PersistPreparedDraftInTransactionAsync(workspaceId, initialGeneration, prepared, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetPatternDetailAsync(persisted.CardId, ct);
    }

    internal async Task<PreparedPatternDraft> PrepareDraftInternalAsync(
        Guid workspaceId,
        List<Guid> sourceIds,
        CancellationToken ct)
    {
        var sourceInputs = await LoadVerifiedSourceInputsAsync(workspaceId, sourceIds, ct);

        await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
        using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

        var draftAi = await draftService.ProposeAsync(new DraftAiInput(sourceInputs), ct);
        var sanitizedContent = ValidateAndNormalizePatternContent(draftAi.ProposedContent, sourceInputs);
        var expectedPairs = sourceInputs.ToDictionary(s => s.ReportId, s => s.AnalysisId);

        return new PreparedPatternDraft(sourceIds, sanitizedContent, expectedPairs);
    }

    internal async Task<PersistedPatternDraft> PersistPreparedDraftInTransactionAsync(
        Guid workspaceId,
        int expectedGeneration,
        PreparedPatternDraft prepared,
        CancellationToken ct)
    {
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, expectedGeneration, ct);

        var stillValidSources = await LoadVerifiedSourceInputsAsync(workspaceId, prepared.SourceIds, ct);
        foreach (var src in stillValidSources)
        {
            if (!prepared.ExpectedAnalysisByReport.TryGetValue(src.ReportId, out var expectedAnalysisId) ||
                src.AnalysisId != expectedAnalysisId)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "SOURCE_ANALYSIS_CHANGED",
                    "Kết quả phân tích của báo cáo nguồn đã thay đổi",
                    "Một hoặc nhiều báo cáo nguồn vừa có lượt phân tích mới hơn trong khi tạo bản nháp. Vui lòng thử lại trên dữ liệu mới nhất.");
            }
        }

        var sanitizedContent = ValidateAndNormalizePatternContent(prepared.Content, stillValidSources);

        var now = DateTimeOffset.UtcNow;
        var existingCodes = await db.PatternCards.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId)
            .Select(c => c.Code)
            .ToListAsync(ct);

        var maxNum = 0;
        foreach (var code in existingCodes)
        {
            if (code.StartsWith("PAT-", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(code[4..], out var parsed) &&
                parsed > maxNum)
            {
                maxNum = parsed;
            }
        }

        var cardCode = $"PAT-{(maxNum + 1):D3}";
        var cardId = Guid.NewGuid();
        var versionId = Guid.NewGuid();

        var card = new PatternCardEntity
        {
            Id = cardId,
            WorkspaceId = workspaceId,
            Code = cardCode,
            Title = sanitizedContent.Title,
            ActiveVersionId = null,
            Status = DomainStates.CardStatus.DraftOnly,
            CreatedAt = now,
            UpdatedAt = now
        };

        var version = new PatternVersionEntity
        {
            Id = versionId,
            WorkspaceId = workspaceId,
            PatternId = cardId,
            VersionNo = 1,
            State = DomainStates.VersionState.Draft,
            ContentJson = JsonSerializer.Serialize(sanitizedContent, JsonOpts),
            RevisionToken = SessionCookieHelper.GenerateOpaqueToken(),
            ReviewConfirmed = false,
            CreatedBy = sessionContext.SessionId,
            CreatedAt = now
        };

        db.PatternCards.Add(card);
        db.PatternVersions.Add(version);
        foreach (var sr in sanitizedContent.SourceRefs)
        {
            db.PatternSources.Add(new PatternSourceEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                VersionId = versionId,
                ReportId = sr.ReportId,
                AnalysisId = sr.AnalysisId,
                SourceNote = redactionService.SanitizeAuditReason(sr.Note)
            });
        }

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "pattern_draft_created",
            TargetType = "pattern_card",
            TargetId = cardId,
            Reason = $"Created draft v1 from {sanitizedContent.SourceRefs.Count} reviewed report(s).",
            CreatedAt = now
        });

        return new PersistedPatternDraft(cardId, versionId, cardCode);
    }

    internal sealed record PreparedPatternDraft(
        List<Guid> SourceIds,
        PatternContentDto Content,
        Dictionary<Guid, Guid> ExpectedAnalysisByReport);

    internal sealed record PersistedPatternDraft(
        Guid CardId,
        Guid VersionId,
        string CardCode);

    public async Task<PagedResponse<PatternCardListItemDto>> ListPatternsAsync(
        string? statusFilter,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = db.PatternCards.AsNoTracking().Where(c => c.WorkspaceId == workspaceId);

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var s = statusFilter.Trim().ToLowerInvariant();
            if (s == "draft")
            {
                var draftPatternIds = db.PatternVersions
                    .Where(v => v.WorkspaceId == workspaceId && v.State == DomainStates.VersionState.Draft)
                    .Select(v => v.PatternId);
                query = query.Where(c => c.Status == DomainStates.CardStatus.DraftOnly || draftPatternIds.Contains(c.Id));
            }
            else
            {
                query = query.Where(c => c.Status == s);
            }
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => c.Title.Contains(term) || c.Code.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var cards = await query
            .OrderByDescending(c => c.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var cardIds = cards.Select(c => c.Id).ToList();
        var versions = await db.PatternVersions.AsNoTracking()
            .Where(v => v.WorkspaceId == workspaceId && cardIds.Contains(v.PatternId))
            .ToListAsync(ct);

        var activeVerIds = cards.Where(c => c.ActiveVersionId.HasValue).Select(c => c.ActiveVersionId!.Value).ToList();
        var latestVerIds = versions.GroupBy(v => v.PatternId).Select(g => g.OrderByDescending(x => x.VersionNo).First().Id).ToList();
        var sourceRefTargetVersions = activeVerIds.Concat(latestVerIds).Distinct().ToList();

        var sourceCounts = await db.PatternSources.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && sourceRefTargetVersions.Contains(s.VersionId))
            .GroupBy(s => s.VersionId)
            .Select(g => new { VersionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.VersionId, x => x.Count, ct);

        var items = cards.Select(c =>
        {
            var cardVersions = versions.Where(v => v.PatternId == c.Id).ToList();
            var activeVer = c.ActiveVersionId.HasValue
                ? cardVersions.FirstOrDefault(v => v.Id == c.ActiveVersionId.Value)
                : null;
            var latestVer = cardVersions.OrderByDescending(v => v.VersionNo).FirstOrDefault();
            var hasDraft = cardVersions.Any(v => v.State == DomainStates.VersionState.Draft);
            var refVerId = activeVer?.Id ?? latestVer?.Id ?? Guid.Empty;
            var srcCount = sourceCounts.GetValueOrDefault(refVerId, 0);

            return new PatternCardListItemDto(
                c.Id,
                c.Code,
                c.Title,
                c.Status,
                activeVer?.VersionNo,
                latestVer?.VersionNo ?? 1,
                hasDraft,
                srcCount,
                c.UpdatedAt);
        }).ToList();

        return new PagedResponse<PatternCardListItemDto>(items, page, pageSize, total);
    }

    public async Task<PatternCardDetailResponse> GetPatternDetailAsync(Guid patternId, CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;

        var card = await db.PatternCards.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct)
            ?? throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại trong workspace.");

        var versions = await db.PatternVersions.AsNoTracking()
            .Where(v => v.WorkspaceId == workspaceId && v.PatternId == patternId)
            .OrderByDescending(v => v.VersionNo)
            .ToListAsync(ct);

        var audits = await db.AuditEvents.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.TargetType == "pattern_card" && a.TargetId == patternId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(40)
            .Select(a => new AuditEventDto(a.Id, a.ActorRole, a.Action, a.TargetType, a.TargetId, a.Reason, a.CreatedAt))
            .ToListAsync(ct);

        var versionDtos = versions.Select(v =>
        {
            var content = JsonSerializer.Deserialize<PatternContentDto>(v.ContentJson, JsonOpts)!;
            return new PatternVersionDetailDto(
                v.Id,
                v.VersionNo,
                v.State,
                v.RevisionToken,
                v.ReviewConfirmed,
                v.ReviewReason,
                v.RejectionReason,
                v.RevocationReason,
                v.CreatedAt,
                v.ApprovedAt,
                v.RevokedAt,
                content);
        }).ToList();

        return new PatternCardDetailResponse(
            card.Id,
            card.Code,
            card.Title,
            card.Status,
            card.ActiveVersionId,
            versionDtos,
            audits);
    }

    public async Task<PatternCardDetailResponse> UpdateDraftAsync(
        Guid patternId,
        Guid versionId,
        UpdatePatternDraftRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var sourceIds = (request.Content.SourceRefs ?? []).Select(s => s.ReportId).Distinct().ToList();
        if (sourceIds.Count == 0)
        {
            throw new ApiProblemException(422, "SOURCE_REFS_REQUIRED", "Thiếu báo cáo nguồn", "Pattern Card bắt buộc tham chiếu ít nhất 1 báo cáo nguồn hợp lệ.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);
        var isPg = WorkspaceLockHelper.IsPostgres(db);

        var card = isPg
            ? await db.PatternCards
                .FromSqlInterpolated($"SELECT * FROM pattern_cards WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {patternId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.PatternCards
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct);
        if (card is null)
        {
            throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");
        }

        var version = await db.PatternVersions
            .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.Id == versionId, ct)
            ?? throw new ApiProblemException(404, "VERSION_NOT_FOUND", "Không tìm thấy phiên bản", "Phiên bản Pattern Card không tồn tại.");

        if (version.State != DomainStates.VersionState.Draft)
        {
            throw new ApiProblemException(409, "VERSION_NOT_DRAFT", "Chỉ được sửa bản nháp", "Phiên bản đã duyệt, bị từ chối hoặc thu hồi là bất biến, không thể chỉnh sửa trực tiếp.");
        }

        EnsureRevisionTokenMatch(version.RevisionToken, request.RevisionToken);

        var verifiedSources = await LoadVerifiedSourceInputsAsync(workspaceId, sourceIds, ct);
        var sanitized = ValidateAndNormalizePatternContent(request.Content, verifiedSources);

        version.ContentJson = JsonSerializer.Serialize(sanitized, JsonOpts);
        version.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        if (card.ActiveVersionId is null)
        {
            card.Title = sanitized.Title;
        }
        card.UpdatedAt = DateTimeOffset.UtcNow;

        var oldSources = await db.PatternSources
            .Where(s => s.WorkspaceId == workspaceId && s.VersionId == versionId)
            .ToListAsync(ct);
        db.PatternSources.RemoveRange(oldSources);

        foreach (var sr in sanitized.SourceRefs)
        {
            db.PatternSources.Add(new PatternSourceEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                VersionId = versionId,
                ReportId = sr.ReportId,
                AnalysisId = sr.AnalysisId,
                SourceNote = redactionService.SanitizeAuditReason(sr.Note)
            });
        }

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "pattern_draft_updated",
            TargetType = "pattern_card",
            TargetId = patternId,
            Reason = $"Updated draft v{version.VersionNo}",
            CreatedAt = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetPatternDetailAsync(patternId, ct);
    }

    public async Task<PatternCardDetailResponse> ApproveDraftAsync(
        Guid patternId,
        Guid versionId,
        ApprovePatternVersionRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        if (!request.ReviewConfirmed)
        {
            throw new ApiProblemException(422, "REVIEW_CONFIRMATION_REQUIRED", "Chưa xác nhận kiểm chứng", "Chuyên viên phải đánh dấu xác nhận đã kiểm tra báo cáo nguồn và nội dung trước khi phát hành Pattern Card.");
        }

        var rawReason = request.Reason?.Trim() ?? string.Empty;
        if (rawReason.Length < 5 || rawReason.Length > 1000)
        {
            throw new ApiProblemException(422, "APPROVAL_REASON_REQUIRED", "Bắt buộc nhập ghi chú phê duyệt", "Ghi chú phê duyệt phải từ 5 đến 1000 ký tự.");
        }
        var reason = redactionService.SanitizeAuditReason(rawReason);

        var versionSnapshot = await db.PatternVersions.AsNoTracking()
            .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.Id == versionId, ct)
            ?? throw new ApiProblemException(404, "VERSION_NOT_FOUND", "Không tìm thấy phiên bản", "Phiên bản không tồn tại.");

        if (versionSnapshot.State != DomainStates.VersionState.Draft)
        {
            throw new ApiProblemException(409, "VERSION_NOT_DRAFT", "Phiên bản không còn ở trạng thái nháp", "Phiên bản này đã được xử lý trước đó.");
        }

        EnsureRevisionTokenMatch(versionSnapshot.RevisionToken, request.RevisionToken);

        var content = JsonSerializer.Deserialize<PatternContentDto>(versionSnapshot.ContentJson, JsonOpts)
                      ?? throw new ApiProblemException(422, "INVALID_CONTENT", "Nội dung nháp không hợp lệ", "Không thể đọc nội dung Pattern Card.");

        var sourceIds = content.SourceRefs.Select(s => s.ReportId).Distinct().ToList();
        var verifiedSources = await LoadVerifiedSourceInputsAsync(workspaceId, sourceIds, ct);
        var validatedContent = ValidateAndNormalizePatternContent(content, verifiedSources);

        // FIX-05: Enforce unified quota & concurrency slot BEFORE billable approval embedding call
        await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
        using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

        // Compute vector BEFORE opening DB transaction (IMPLEMENT.md §7.5: if AI fails, draft stays draft)
        var descriptor = DescriptorBuilder.BuildPatternDescriptor(validatedContent);
        var embedding = await embeddingService.EmbedAsync(descriptor, ct);

        if (BeforeApproveTransactionForTesting is not null)
        {
            await BeforeApproveTransactionForTesting();
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);

        // Re-verify source reports still valid in workspace before committing approval
        var recheckedSources = await LoadVerifiedSourceInputsAsync(workspaceId, sourceIds, ct);
        validatedContent = ValidateAndNormalizePatternContent(validatedContent, recheckedSources);

        var isPg = WorkspaceLockHelper.IsPostgres(db);
        var card = isPg
            ? await db.PatternCards
                .FromSqlInterpolated($"SELECT * FROM pattern_cards WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {patternId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.PatternCards
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct);
        if (card is null)
        {
            throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");
        }

        var version = await db.PatternVersions
            .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.Id == versionId, ct)
            ?? throw new ApiProblemException(404, "VERSION_NOT_FOUND", "Không tìm thấy phiên bản", "Phiên bản không tồn tại.");

        if (version.State != DomainStates.VersionState.Draft)
        {
            throw new ApiProblemException(409, "CONCURRENT_VERSION_STATE_CHANGE", "Xung đột phê duyệt đồng thời", "Phiên bản nháp vừa được xử lý bởi một yêu cầu khác.");
        }

        EnsureRevisionTokenMatch(version.RevisionToken, request.RevisionToken);

        var now = DateTimeOffset.UtcNow;

        // Supersede previous active version and flush first inside the same transaction
        // so the filtered unique index (WorkspaceId, PatternId) WHERE State='approved' is never violated by EF batch ordering.
        var prevApproved = await db.PatternVersions
            .Where(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.State == DomainStates.VersionState.Approved)
            .ToListAsync(ct);
        if (prevApproved.Count > 0)
        {
            foreach (var prev in prevApproved)
            {
                prev.State = DomainStates.VersionState.Superseded;
                prev.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();
            }
            await db.SaveChangesAsync(ct);
        }

        db.PatternVectors.Add(new PatternVectorEntity
        {
            WorkspaceId = workspaceId,
            VersionId = version.Id,
            PatternId = patternId,
            Model = embedding.Model,
            Dimension = embedding.Vector.Length,
            Embedding = isPg ? new Vector(embedding.Vector) : null,
            EmbeddingFallbackJson = JsonSerializer.Serialize(embedding.Vector),
            DescriptorVersion = _aiOpts.DescriptorVersion,
            CreatedAt = now
        });

        version.ContentJson = JsonSerializer.Serialize(validatedContent, JsonOpts);
        version.State = DomainStates.VersionState.Approved;
        version.ReviewConfirmed = true;
        version.ReviewedBy = sessionContext.SessionId;
        version.ReviewReason = reason;
        version.ApprovedAt = now;
        version.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        card.Title = validatedContent.Title;
        card.ActiveVersionId = version.Id;
        card.Status = DomainStates.CardStatus.Active;
        card.UpdatedAt = now;

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = $"pattern_version_approved_v{version.VersionNo}",
            TargetType = "pattern_card",
            TargetId = patternId,
            Reason = reason,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ApiProblemException(
                409,
                "CONCURRENT_VERSION_STATE_CHANGE",
                "Xung đột phê duyệt đồng thời",
                "Phiên bản nháp vừa được xử lý bởi một yêu cầu khác.");
        }
        await tx.CommitAsync(ct);

        return await GetPatternDetailAsync(patternId, ct);
    }

    public async Task<PatternCardDetailResponse> RejectDraftAsync(
        Guid patternId,
        Guid versionId,
        RejectPatternVersionRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var rawReason = request.Reason?.Trim() ?? string.Empty;
        if (rawReason.Length < 5 || rawReason.Length > 1000)
        {
            throw new ApiProblemException(422, "REJECT_REASON_REQUIRED", "Bắt buộc nhập lý do từ chối", "Lý do từ chối bản nháp phải từ 5 đến 1000 ký tự.");
        }
        var reason = redactionService.SanitizeAuditReason(rawReason);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);
        var isPg = WorkspaceLockHelper.IsPostgres(db);
        var card = isPg
            ? await db.PatternCards
                .FromSqlInterpolated($"SELECT * FROM pattern_cards WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {patternId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.PatternCards
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct);
        if (card is null)
        {
            throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");
        }

        var version = await db.PatternVersions
            .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.Id == versionId, ct)
            ?? throw new ApiProblemException(404, "VERSION_NOT_FOUND", "Không tìm thấy phiên bản", "Phiên bản không tồn tại.");

        if (version.State != DomainStates.VersionState.Draft)
        {
            throw new ApiProblemException(409, "VERSION_NOT_DRAFT", "Chỉ được từ chối bản nháp", "Phiên bản này không còn ở trạng thái nháp.");
        }

        EnsureRevisionTokenMatch(version.RevisionToken, request.RevisionToken);

        var now = DateTimeOffset.UtcNow;
        version.State = DomainStates.VersionState.Rejected;
        version.ReviewedBy = sessionContext.SessionId;
        version.RejectionReason = reason;
        version.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();
        card.UpdatedAt = now;

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = $"pattern_version_rejected_v{version.VersionNo}",
            TargetType = "pattern_card",
            TargetId = patternId,
            Reason = reason,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetPatternDetailAsync(patternId, ct);
    }

    public async Task<PatternCardDetailResponse> CreateRevisionDraftAsync(
        Guid patternId,
        CreatePatternRevisionRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var cardSnapshot = await db.PatternCards.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct)
            ?? throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");

        var initialActiveVersionId = cardSnapshot.ActiveVersionId;

        var existingDraft = await db.PatternVersions.AsNoTracking()
            .AnyAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.State == DomainStates.VersionState.Draft, ct);
        if (existingDraft)
        {
            throw new ApiProblemException(409, "DRAFT_ALREADY_EXISTS", "Đã có bản nháp đang chờ xử lý", "Vui lòng chỉnh sửa, duyệt hoặc từ chối bản nháp hiện có trước khi tạo revision mới.");
        }

        PatternContentDto? activeContent = null;
        if (initialActiveVersionId.HasValue)
        {
            var activeVer = await db.PatternVersions.AsNoTracking()
                .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.Id == initialActiveVersionId.Value, ct);
            if (activeVer is not null)
            {
                activeContent = JsonSerializer.Deserialize<PatternContentDto>(activeVer.ContentJson, JsonOpts);
            }
        }

        var requestedIds = (request.SourceReportIds ?? []).Distinct().ToList();
        if (requestedIds.Count == 0 && activeContent is not null)
        {
            requestedIds = activeContent.SourceRefs.Select(s => s.ReportId).Distinct().ToList();
        }
        else if (activeContent is not null)
        {
            requestedIds = activeContent.SourceRefs.Select(s => s.ReportId)
                .Concat(requestedIds)
                .Distinct()
                .Take(10)
                .ToList();
        }

        if (requestedIds.Count == 0)
        {
            throw new ApiProblemException(422, "SOURCE_REFS_REQUIRED", "Cần ít nhất 1 báo cáo nguồn", "Chọn ít nhất 1 báo cáo đã phân tích để đề xuất phiên bản mới.");
        }

        var verifiedSources = await LoadVerifiedSourceInputsAsync(workspaceId, requestedIds, ct);

        await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
        using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

        var draftAi = await draftService.ProposeAsync(new DraftAiInput(verifiedSources, activeContent), ct);
        var sanitized = ValidateAndNormalizePatternContent(draftAi.ProposedContent, verifiedSources);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);

        var isPg = WorkspaceLockHelper.IsPostgres(db);
        var trackedCard = isPg
            ? await db.PatternCards
                .FromSqlInterpolated($"SELECT * FROM pattern_cards WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {patternId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.PatternCards
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct);
        if (trackedCard is null)
        {
            throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");
        }

        if (initialActiveVersionId.HasValue && trackedCard.ActiveVersionId != initialActiveVersionId)
        {
            throw new ApiProblemException(
                409,
                "CARD_ACTIVE_VERSION_CHANGED",
                "Trạng thái Pattern Card vừa thay đổi trong khi tạo revision",
                "Phiên bản đang hoạt động đã bị thu hồi hoặc thay thế đồng thời. Vui lòng tải lại thẻ.");
        }

        var draftCreatedConcurrently = await db.PatternVersions
            .AnyAsync(v => v.WorkspaceId == workspaceId && v.PatternId == patternId && v.State == DomainStates.VersionState.Draft, ct);
        if (draftCreatedConcurrently)
        {
            throw new ApiProblemException(409, "DRAFT_ALREADY_EXISTS", "Đã có bản nháp vừa được tạo", "Một yêu cầu đồng thời vừa tạo bản nháp mới.");
        }

        var maxVer = await db.PatternVersions
            .Where(v => v.WorkspaceId == workspaceId && v.PatternId == patternId)
            .Select(v => (int?)v.VersionNo)
            .MaxAsync(ct) ?? 0;

        var now = DateTimeOffset.UtcNow;
        var newVersionId = Guid.NewGuid();
        var newVer = new PatternVersionEntity
        {
            Id = newVersionId,
            WorkspaceId = workspaceId,
            PatternId = patternId,
            VersionNo = maxVer + 1,
            State = DomainStates.VersionState.Draft,
            ContentJson = JsonSerializer.Serialize(sanitized, JsonOpts),
            RevisionToken = SessionCookieHelper.GenerateOpaqueToken(),
            ReviewConfirmed = false,
            CreatedBy = sessionContext.SessionId,
            CreatedAt = now
        };

        db.PatternVersions.Add(newVer);
        foreach (var sr in sanitized.SourceRefs)
        {
            db.PatternSources.Add(new PatternSourceEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                VersionId = newVersionId,
                ReportId = sr.ReportId,
                AnalysisId = sr.AnalysisId,
                SourceNote = redactionService.SanitizeAuditReason(sr.Note)
            });
        }

        trackedCard.UpdatedAt = now;
        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = $"pattern_revision_draft_v{newVer.VersionNo}",
            TargetType = "pattern_card",
            TargetId = patternId,
            Reason = $"Created revision draft v{newVer.VersionNo}",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await GetPatternDetailAsync(patternId, ct);
    }

    public async Task<PatternCardDetailResponse> RevokeCardAsync(
        Guid patternId,
        RevokePatternCardRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var rawReason = request.Reason?.Trim() ?? string.Empty;
        if (rawReason.Length < 5 || rawReason.Length > 1000)
        {
            throw new ApiProblemException(422, "REVOKE_REASON_REQUIRED", "Bắt buộc nhập lý do thu hồi", "Lý do thu hồi Pattern Card phải từ 5 đến 1000 ký tự.");
        }
        var reason = redactionService.SanitizeAuditReason(rawReason);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(db, workspaceId, initialGeneration, ct);
        var isPg = WorkspaceLockHelper.IsPostgres(db);
        var card = isPg
            ? await db.PatternCards
                .FromSqlInterpolated($"SELECT * FROM pattern_cards WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {patternId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.PatternCards
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == patternId, ct);
        if (card is null)
        {
            throw new ApiProblemException(404, "PATTERN_NOT_FOUND", "Không tìm thấy Pattern Card", "Pattern Card không tồn tại.");
        }

        if (card.ActiveVersionId is null || card.ActiveVersionId.Value != request.ActiveVersionId)
        {
            throw new ApiProblemException(409, "ACTIVE_VERSION_MISMATCH", "Phiên bản đang hoạt động không khớp", "Pattern Card chưa có phiên bản active hoặc đã bị thay đổi.");
        }

        var activeVer = await db.PatternVersions
            .FirstAsync(v => v.WorkspaceId == workspaceId && v.Id == card.ActiveVersionId.Value, ct);

        var now = DateTimeOffset.UtcNow;
        activeVer.State = DomainStates.VersionState.Revoked;
        activeVer.RevokedAt = now;
        activeVer.RevocationReason = reason;
        activeVer.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        card.ActiveVersionId = null;
        card.Status = DomainStates.CardStatus.Revoked;
        card.UpdatedAt = now;

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = $"pattern_card_revoked_v{activeVer.VersionNo}",
            TargetType = "pattern_card",
            TargetId = patternId,
            Reason = reason,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetPatternDetailAsync(patternId, ct);
    }

    private async Task<List<DraftSourceReportInput>> LoadVerifiedSourceInputsAsync(
        Guid workspaceId,
        List<Guid> reportIds,
        CancellationToken ct)
    {
        var reports = await db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && reportIds.Contains(r.Id) && r.Status == DomainStates.Report.Analyzed)
            .ToListAsync(ct);

        if (reports.Count != reportIds.Count)
        {
            throw new ApiProblemException(
                422,
                "UNANALYZED_OR_FOREIGN_SOURCE_REPORT",
                "Báo cáo nguồn không hợp lệ",
                "Tất cả báo cáo nguồn phải thuộc workspace hiện tại và đã hoàn tất phân tích AI.");
        }

        var analyses = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && reportIds.Contains(a.ReportId) && !a.InFlight && a.ExtractionJson != null)
            .ToListAsync(ct);

        var latestByReport = analyses
            .GroupBy(a => a.ReportId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.AttemptNo).First());

        var result = new List<DraftSourceReportInput>();
        foreach (var r in reports)
        {
            if (!latestByReport.TryGetValue(r.Id, out var latest))
            {
                throw new ApiProblemException(422, "MISSING_EXTRACTION", "Thiếu kết quả trích xuất", "Báo cáo nguồn chưa có bản ghi trích xuất hợp lệ.");
            }
            var ext = JsonSerializer.Deserialize<ExtractionSchemaDto>(latest.ExtractionJson!, JsonOpts)!;
            result.Add(new DraftSourceReportInput(r.Id, latest.Id, r.SourceTextRedacted, ext));
        }

        return result;
    }

    internal static PatternContentDto ValidateAndNormalizePatternContent(
        PatternContentDto raw,
        IReadOnlyList<DraftSourceReportInput> authorizedSources)
    {
        var title = raw.Title?.Trim() ?? string.Empty;
        if (title.Length is < 4 or > 180)
        {
            throw new ApiProblemException(422, "INVALID_PATTERN_TITLE", "Tiêu đề Pattern Card không hợp lệ", "Tiêu đề phải từ 4 đến 180 ký tự.");
        }

        var objective = raw.Objective?.Trim() ?? string.Empty;
        if (objective.Length is < 5 or > 400)
        {
            throw new ApiProblemException(422, "INVALID_PATTERN_OBJECTIVE", "Mục đích kịch bản không hợp lệ", "Mục đích kịch bản phải từ 5 đến 400 ký tự.");
        }

        var steps = CleanList(raw.BehaviorSteps, 8, 140);
        var indicators = CleanList(raw.Indicators, 8, 140);
        var exclusions = CleanList(raw.ExclusionConditions, 6, 200);
        var variants = CleanList(raw.Variants, 6, 180);
        var advice = CleanList(raw.PreventionAdvice, 6, 260);

        if (steps.Count == 0 || indicators.Count == 0 || exclusions.Count == 0 || advice.Count == 0)
        {
            throw new ApiProblemException(
                422,
                "INCOMPLETE_PATTERN_CARD",
                "Thiếu thông tin bắt buộc của Pattern Card",
                "Pattern Card bắt buộc có cấu trúc hành vi, dấu hiệu nhận diện, điều kiện loại trừ và khuyến nghị phòng ngừa.");
        }

        var sourceWhitelist = authorizedSources.ToDictionary(s => s.ReportId);
        var validatedRefs = new List<PatternSourceRefDto>();

        foreach (var sr in raw.SourceRefs ?? [])
        {
            if (!sourceWhitelist.TryGetValue(sr.ReportId, out var authSrc))
            {
                throw new ApiProblemException(422, "UNAUTHORIZED_SOURCE_REF", "Tham chiếu báo cáo nguồn không hợp lệ", "Không được tham chiếu báo cáo ngoài danh sách được phép.");
            }

            if (validatedRefs.All(x => x.ReportId != authSrc.ReportId))
            {
                var note = string.IsNullOrWhiteSpace(sr.Note)
                    ? "Báo cáo nguồn đã kiểm chứng."
                    : sr.Note.Trim()[..Math.Min(200, sr.Note.Trim().Length)];
                validatedRefs.Add(new PatternSourceRefDto(authSrc.ReportId, authSrc.AnalysisId, note));
            }
        }

        if (validatedRefs.Count == 0)
        {
            validatedRefs = authorizedSources
                .Select(a => new PatternSourceRefDto(a.ReportId, a.AnalysisId, "Báo cáo nguồn đã kiểm chứng."))
                .ToList();
        }

        var suspectedType = DomainStates.SuspectedType.All.Contains(raw.SuspectedType)
            ? raw.SuspectedType
            : authorizedSources[0].Extraction.SuspectedType;

        return new PatternContentDto(
            title,
            suspectedType,
            objective,
            steps,
            indicators,
            exclusions,
            variants,
            advice,
            validatedRefs);
    }

    private static void EnsureRevisionTokenMatch(string expected, string? provided)
    {
        if (string.IsNullOrWhiteSpace(provided) || !string.Equals(expected, provided.Trim(), StringComparison.Ordinal))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "REVISION_TOKEN_MISMATCH",
                "Xung đột phiên bản chỉnh sửa (Optimistic Concurrency)",
                "Bản nháp đã thay đổi từ một phiên khác. Vui lòng tải lại trước khi lưu hoặc phê duyệt.");
        }
    }

    private static List<string> CleanList(IReadOnlyList<string>? list, int maxItems, int maxLen)
    {
        if (list is null) return [];
        return list
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Select(x => x.Length <= maxLen ? x : x[..maxLen])
            .Distinct(StringComparer.Ordinal)
            .Take(maxItems)
            .ToList();
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is Npgsql.PostgresException pgEx && pgEx.SqlState == "23505")
        {
            return pgEx.ConstraintName is "PK_pattern_vectors" or "IX_pattern_versions_WorkspaceId_PatternId"
                   || pgEx.TableName is "pattern_vectors" or "pattern_versions";
        }

        if (ex.InnerException is Microsoft.Data.Sqlite.SqliteException sqEx
            && sqEx.SqliteErrorCode == 19
            && sqEx.SqliteExtendedErrorCode is 2067 or 1555)
        {
            return true;
        }

        return false;
    }
}
