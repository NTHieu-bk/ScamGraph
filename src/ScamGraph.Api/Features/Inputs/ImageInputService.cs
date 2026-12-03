using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Inputs;

public sealed partial class ImageInputService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    InputValidationService inputValidation,
    RedactionAndEntityService redactionService,
    IImageExtractionService imageExtractionService,
    IOptions<DemoOptions> demoOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    private readonly DemoOptions _demoOpts = demoOptions.Value;
    private readonly FeatureFlagsOptions _features = featureFlagsOptions.Value;

    public async Task<ImageExtractResponse> ExtractFromMultipartAsync(HttpContext http, CancellationToken ct)
    {
        if (!_features.ImageInputEnabled || !_features.LegacyImageOcrEndpointEnabled)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "FEATURE_DISABLED",
                "Điểm cuối trích xuất ảnh cũ đã tắt",
                "Luồng chính sử dụng trực tiếp /api/v1/protect/submit đa phương thức; chỉ bật điểm cuối dự phòng này khi cấu hình tường minh cả LegacyImageOcrEndpointEnabled và thông số Vision riêng.");
        }

        sessionContext.EnsureAuthenticated();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        if (!http.Request.HasFormContentType)
        {
            throw new ApiProblemException(
                StatusCodes.Status415UnsupportedMediaType,
                "UNSUPPORTED_IMAGE_TYPE",
                "Yêu cầu phải dùng multipart/form-data",
                "Vui lòng tải ảnh qua biểu mẫu multipart/form-data.");
        }

        var formOpts = new FormOptions
        {
            MultipartBodyLengthLimit = InputValidationService.MaxRequestBodyBytes,
            ValueCountLimit = 8,
            KeyLengthLimit = 64,
            ValueLengthLimit = 256,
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
                "Kích thước ảnh tải lên vượt giới hạn 2 MB",
                "Dung lượng tệp tối đa cho phép là 2 MB (PNG hoặc JPEG).");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Kích thước ảnh tải lên vượt giới hạn 2 MB",
                "Dung lượng tệp tối đa cho phép là 2 MB (PNG hoặc JPEG).");
        }
        catch (InvalidDataException)
        {
            throw new ApiProblemException(
                StatusCodes.Status400BadRequest,
                "INVALID_MULTIPART_REQUEST",
                "Dữ liệu tải ảnh không hợp lệ",
                "Biểu mẫu tải ảnh bị lỗi hoặc vượt quá số trường cho phép.");
        }

        // Reject any external image URL parameters strictly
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
                "Chưa xác nhận ảnh chỉ chứa dữ liệu giả lập",
                "Vui lòng tích xác nhận ảnh không chứa OTP, mật khẩu, số thẻ hay thông tin tài chính thật.");
        }

        if (form.Files.Count != 1)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "EXACTLY_ONE_IMAGE_REQUIRED",
                "Cần đúng một tệp ảnh mỗi lượt",
                "Mỗi lượt trích xuất chỉ cho phép tải lên duy nhất 1 tệp ảnh PNG hoặc JPEG.");
        }

        var file = form.Files.GetFile("image") ?? form.Files[0];
        if (!string.Equals(file.Name, "image", StringComparison.Ordinal))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE_FIELD",
                "Tên trường tệp ảnh không hợp lệ",
                "Tệp ảnh phải được gửi dưới trường 'image'.");
        }

        if (file.Length <= 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Tệp ảnh rỗng",
                "Vui lòng chọn một ảnh PNG hoặc JPEG hợp lệ.");
        }

        if (file.Length > InputValidationService.MaxImageFileBytes)
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Ảnh vượt quá giới hạn 2 MB",
                "Vui lòng chọn ảnh có dung lượng tối đa 2 MB.");
        }

        var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        if (!string.IsNullOrEmpty(ext) && ext is not (".png" or ".jpg" or ".jpeg"))
        {
            throw new ApiProblemException(
                StatusCodes.Status415UnsupportedMediaType,
                "UNSUPPORTED_IMAGE_TYPE",
                "Định dạng ảnh không được hỗ trợ",
                "Chỉ chấp nhận tệp ảnh .png, .jpg hoặc .jpeg.");
        }

        var rawBytes = new byte[file.Length];
        try
        {
            await using var readStream = file.OpenReadStream();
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

            // Validate magic bytes, dimensions, frame count and re-encode cleanly in RAM (strips EXIF/XMP/ICC) with bounded concurrency BEFORE quota spend
            var clean = await inputValidation.ValidateAndStripMetadataAsync(rawBytes, file.ContentType, ct);

            await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
            using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

            var aiRes = await imageExtractionService.ExtractTextFromImageAsync(clean.CleanBytes, clean.MimeType, ct);

            // Reverify workspace active generation after external AI call (prevent stale write/leak across reset)
            var liveWorkspace = await db.Workspaces.AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == workspaceId, ct);
            if (liveWorkspace is null ||
                liveWorkspace.Status != DomainStates.Workspace.Active ||
                liveWorkspace.Generation != initialGeneration)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "WORKSPACE_GENERATION_CHANGED",
                    "Workspace vừa được đặt lại",
                    "Phiên hoặc thế hệ workspace đã thay đổi trong lúc trích xuất ảnh. Kết quả cũ đã bị hủy.");
            }

            if (aiRes.Payload.Unreadable || string.IsNullOrWhiteSpace(aiRes.Payload.ExtractedText))
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "IMAGE_UNREADABLE",
                    "Không thể đọc nội dung chữ trong ảnh",
                    "Ảnh mờ, trống hoặc không có văn bản rõ ràng. Vui lòng chọn ảnh chụp rõ nét hơn hoặc nhập văn bản trực tiếp.");
            }

            var normalizedText = Regex.Replace(
                aiRes.Payload.ExtractedText.Normalize(NormalizationForm.FormKC).Replace("\r\n", "\n").Replace('\r', '\n').Trim(),
                @"\n{3,}",
                "\n\n");

            // Reject prohibited OTP / PIN / password / payment PAN across full extracted text BEFORE length check/truncation
            var fullSecretCheck = redactionService.ValidateAndRedact(normalizedText, int.MaxValue);
            if (fullSecretCheck.IsRejectedSensitive)
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    fullSecretCheck.RejectionCode ?? "SENSITIVE_SECRET_DETECTED",
                    "Phát hiện dữ liệu nhạy cảm trong nội dung ảnh",
                    fullSecretCheck.RejectionMessage ?? "Ảnh chứa nội dung giống OTP, mật khẩu hoặc số thẻ thanh toán. Vui lòng chỉ sử dụng ảnh giả lập ẩn danh.");
            }

            var truncated = false;
            var warnings = new List<string> { "REVIEW_EXTRACTED_TEXT" };
            if (aiRes.Payload.PartialRead)
            {
                warnings.Add("PARTIAL_TEXT_READ");
            }

            var maxLen = Math.Max(500, _demoOpts.MaxReportLength);
            if (normalizedText.Length > maxLen)
            {
                normalizedText = normalizedText[..maxLen].TrimEnd();
                truncated = true;
                warnings.Add("TRANSCRIPT_TRUNCATED_MAX_LENGTH");
            }

            return new ImageExtractResponse(
                "image",
                normalizedText,
                RequiresUserReview: true,
                warnings,
                truncated);
        }
        finally
        {
            Array.Clear(rawBytes);
        }
    }
}
