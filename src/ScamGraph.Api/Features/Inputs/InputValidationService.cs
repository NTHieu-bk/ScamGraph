using ScamGraph.Api.Infrastructure.Security;
using SkiaSharp;

namespace ScamGraph.Api.Features.Inputs;

public sealed record ValidatedCleanImage(
    byte[] CleanBytes,
    string MimeType,
    int Width,
    int Height);

/// <summary>
/// Validates PNG/JPEG uploads strictly before full decode (magic bytes, header dimensions, <= 2 MiB, <= 4096px, <= 12 MP, single frame)
/// with bounded decoding concurrency and complete decode validation, re-encoding in RAM to strip EXIF/XMP/ICC metadata with zero disk persistence.
/// </summary>
public sealed class InputValidationService
{
    public const int MaxImageFileBytes = 2 * 1024 * 1024; // 2 MiB
    public const int MaxRequestBodyBytes = MaxImageFileBytes + 65_536; // 2 MiB + 64 KiB multipart overhead
    public const int MaxDimension = 4096;
    public const long MaxPixelCount = 12_000_000;
    public const int MaxConcurrentImageDecodes = 2;

    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private readonly SemaphoreSlim _decodeSemaphore = new(MaxConcurrentImageDecodes, MaxConcurrentImageDecodes);

    public async Task<ValidatedCleanImage> ValidateAndStripMetadataAsync(
        byte[] rawBytes,
        string? declaredContentType,
        CancellationToken ct)
    {
        var acquired = await _decodeSemaphore.WaitAsync(TimeSpan.FromSeconds(10), ct);
        if (!acquired)
        {
            throw new ApiProblemException(
                StatusCodes.Status503ServiceUnavailable,
                "IMAGE_DECODE_BUSY",
                "Hệ thống đang xử lý nhiều ảnh đồng thời",
                "Vui lòng thử lại sau vài giây.");
        }

        try
        {
            return ValidateAndStripMetadataCore(rawBytes, declaredContentType);
        }
        finally
        {
            _decodeSemaphore.Release();
        }
    }

    public ValidatedCleanImage ValidateAndStripMetadata(byte[] rawBytes, string? declaredContentType)
    {
        if (!_decodeSemaphore.Wait(TimeSpan.FromSeconds(10)))
        {
            throw new ApiProblemException(
                StatusCodes.Status503ServiceUnavailable,
                "IMAGE_DECODE_BUSY",
                "Hệ thống đang xử lý nhiều ảnh đồng thời",
                "Vui lòng thử lại sau vài giây.");
        }

        try
        {
            return ValidateAndStripMetadataCore(rawBytes, declaredContentType);
        }
        finally
        {
            _decodeSemaphore.Release();
        }
    }

    private static ValidatedCleanImage ValidateAndStripMetadataCore(byte[] rawBytes, string? declaredContentType)
    {
        if (rawBytes is null || rawBytes.Length == 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Tệp ảnh rỗng",
                "Vui lòng chọn ảnh PNG hoặc JPEG hợp lệ.");
        }

        if (rawBytes.Length > MaxImageFileBytes)
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Ảnh vượt quá dung lượng cho phép",
                "Dung lượng ảnh tối đa là 2 MB (2 MiB). Vui lòng chọn ảnh nhỏ hơn.");
        }

        var normContentType = (declaredContentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
        var isDeclaredPng = string.Equals(normContentType, "image/png", StringComparison.Ordinal);
        var isDeclaredJpeg = normContentType is "image/jpeg" or "image/jpg";
        if (!isDeclaredPng && !isDeclaredJpeg)
        {
            throw new ApiProblemException(
                StatusCodes.Status415UnsupportedMediaType,
                "UNSUPPORTED_IMAGE_TYPE",
                "Định dạng ảnh không được hỗ trợ",
                "Hệ thống chỉ chấp nhận ảnh PNG (.png) hoặc JPEG (.jpg, .jpeg).");
        }

        var hasPngMagic = rawBytes.Length >= PngMagic.Length &&
                          rawBytes.AsSpan(0, PngMagic.Length).SequenceEqual(PngMagic);
        var hasJpegMagic = rawBytes.Length >= 3 &&
                           rawBytes[0] == 0xFF && rawBytes[1] == 0xD8 && rawBytes[2] == 0xFF;

        if (!hasPngMagic && !hasJpegMagic)
        {
            throw new ApiProblemException(
                StatusCodes.Status415UnsupportedMediaType,
                "UNSUPPORTED_IMAGE_TYPE",
                "Nội dung tệp không phải ảnh PNG/JPEG hợp lệ",
                "Chữ ký byte (magic bytes) của tệp không khớp định dạng PNG hoặc JPEG.");
        }

        if ((isDeclaredPng && !hasPngMagic) || (isDeclaredJpeg && !hasJpegMagic))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Định dạng khai báo không khớp nội dung ảnh",
                "MIME type của tệp không khớp với dữ liệu ảnh thực tế.");
        }

        using var data = SKData.CreateCopy(rawBytes);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Không thể đọc tệp ảnh",
                "Tệp ảnh bị hỏng hoặc không phải định dạng chuẩn.");
        }

        var expectedFormat = hasPngMagic ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg;
        if (codec.EncodedFormat != expectedFormat)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Định dạng ảnh thực tế không hợp lệ",
                "Hệ thống chỉ giải mã ảnh PNG hoặc JPEG đơn khung hình.");
        }

        // Reject animated / multi-frame images before full allocation
        if (codec.FrameCount > 1)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Không hỗ trợ ảnh động nhiều khung hình",
                "Vui lòng tải ảnh chụp màn hình tĩnh PNG hoặc JPEG (1 khung hình).");
        }

        // Check header dimensions strictly BEFORE decoding pixel buffer (decompression-bomb protection)
        var info = codec.Info;
        var width = info.Width;
        var height = info.Height;
        var pixelCount = (long)width * height;

        if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension || pixelCount > MaxPixelCount)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Kích thước ảnh vượt giới hạn an toàn",
                $"Ảnh tối đa {MaxDimension}×{MaxDimension} pixel và tổng số điểm ảnh ≤ {MaxPixelCount:N0} (12 MP).");
        }

        // Decode into bounded RGBA8888 bitmap & re-encode cleanly to strip all EXIF/XMP/ICC/comment chunks (complete decode strictly required)
        var targetInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(targetInfo);
        var decodeResult = codec.GetPixels(targetInfo, bitmap.GetPixels());
        if (decodeResult != SKCodecResult.Success)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Giải mã pixel ảnh thất bại",
                "Tệp ảnh bị hỏng, cắt cụt hoặc lỗi cấu trúc trong phần dữ liệu điểm ảnh.");
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = expectedFormat == SKEncodedImageFormat.Png
            ? image.Encode(SKEncodedImageFormat.Png, 100)
            : image.Encode(SKEncodedImageFormat.Jpeg, 90);

        if (encoded is null || encoded.Size == 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_IMAGE",
                "Không thể chuẩn hóa lại ảnh",
                "Không thể xử lý an toàn dữ liệu ảnh đầu vào.");
        }

        var cleanBytes = encoded.ToArray();
        if (cleanBytes.Length > MaxImageFileBytes)
        {
            throw new ApiProblemException(
                StatusCodes.Status413PayloadTooLarge,
                "INPUT_IMAGE_TOO_LARGE",
                "Ảnh sau chuẩn hóa vượt quá 2 MB",
                "Vui lòng cắt gọn hoặc chọn ảnh có kích thước nhỏ hơn 2 MB.");
        }

        var cleanMime = expectedFormat == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
        return new ValidatedCleanImage(cleanBytes, cleanMime, width, height);
    }
}
