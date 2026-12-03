using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ScamGraph.Api.Infrastructure.Security;

public sealed record RedactionResult(
    bool IsRejectedSensitive,
    string? RejectionCode,
    string? RejectionMessage,
    string RedactedText,
    Dictionary<string, int> PlaceholderCounts);

public sealed record VerifiedIdentifierMatch(
    string Kind,
    string RawMatchedValue,
    string DisplayMasked,
    string NormalizedKeyHmac,
    int SpanStart,
    int SpanLength,
    bool IsGenericExcluded);

public sealed partial class RedactionAndEntityService
{
    private static readonly HashSet<string> GenericExcludedIdentifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "DEMO_ACCOUNT_MOMO_SUPPORT",
        "DEMO_ACCOUNT_PLATFORM_OFFICIAL",
        "DEMO_ACCOUNT_SYSTEM",
        "DEMO_CONTACT_HOTLINE_1900",
        "DEMO_CONTACT_CSKH_OFFICIAL",
        "DEMO_CONTACT_PLATFORM_SUPPORT",
        "example.invalid",
        "official.invalid",
        "support.invalid",
        "momo-official.invalid",
        "bank-official.invalid"
    };

    // Explicit synthetic demo tokens allowed for safe matching
    [GeneratedRegex(@"\bDEMO_(?:ACCOUNT|DISC|DEC|PREV)_[A-Z0-9_]{2,40}\b", RegexOptions.CultureInvariant)]
    private static partial Regex DemoAccountRegex();

    [GeneratedRegex(@"\bDEMO_CONTACT_[A-Z0-9_]{3,40}\b", RegexOptions.CultureInvariant)]
    private static partial Regex DemoContactRegex();

    [GeneratedRegex(@"\b(?:https?://)?(?<domain>[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\.invalid)(?:/[^\s""'<>]*)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DemoDomainRegex();

    // Sensitive disclosures that must be rejected before external AI calls
    [GeneratedRegex(@"(?i)\b(?:otp|mã\s*otp|mã\s*xác\s*thực|pin|mật\s*khẩu|password|cvv|cvc)\s*[:=-]?\s*[0-9a-zA-Z@#$%^&*]{4,20}\b", RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitSecretDisclosureRegex();

    [GeneratedRegex(@"\b(?:\d[ -]*?){15,19}\b", RegexOptions.CultureInvariant)]
    private static partial Regex CardPanCandidateRegex();

    // Real-looking PII patterns to redact into typed placeholders (hostname-local negative lookahead for .invalid)
    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@(?![A-Za-z0-9.-]*\.invalid\b)[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!DEMO_[A-Z_]*)(?:\+?84|0)(?:3|5|7|8|9)\d{8}\b", RegexOptions.CultureInvariant)]
    private static partial Regex VietnamPhoneRegex();

    [GeneratedRegex(@"(?<!DEMO_[A-Z_]*)\b\d{9,14}\b", RegexOptions.CultureInvariant)]
    private static partial Regex LongDigitAccountOrIdRegex();

    [GeneratedRegex(@"https?://(?![A-Za-z0-9.-]*\.invalid\b)[^\s""'<>]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NonDemoUrlRegex();

    public RedactionResult ValidateAndRedact(string rawInput, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return new RedactionResult(
                true,
                "EMPTY_REPORT",
                "Nội dung báo cáo không được để trống.",
                string.Empty,
                []);
        }

        var normalized = rawInput.Normalize(NormalizationForm.FormKC)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Trim();

        if (normalized.Length > maxLength)
        {
            return new RedactionResult(
                true,
                "REPORT_TOO_LONG",
                $"Nội dung báo cáo vượt quá giới hạn {maxLength} ký tự.",
                string.Empty,
                []);
        }

        // Reject explicit OTP / password / CVV / payment card disclosures rather than sending to AI
        if (ExplicitSecretDisclosureRegex().IsMatch(normalized))
        {
            return new RedactionResult(
                true,
                "SENSITIVE_SECRET_DETECTED",
                "Phát hiện thông tin nhạy cảm (OTP/PIN/mật khẩu/CVV). Vui lòng xóa dữ liệu thực và chỉ nhập nội dung giả lập ẩn danh.",
                string.Empty,
                []);
        }

        foreach (Match panMatch in CardPanCandidateRegex().Matches(normalized))
        {
            var digitsOnly = new string(panMatch.Value.Where(char.IsDigit).ToArray());
            if (digitsOnly.Length is >= 15 and <= 19 && PassesLuhn(digitsOnly))
            {
                return new RedactionResult(
                    true,
                    "PAYMENT_CARD_DETECTED",
                    "Phát hiện chuỗi số giống thẻ thanh toán thật. Demo công khai chỉ chấp nhận dữ liệu giả lập ẩn danh (ví dụ DEMO_ACCOUNT_001).",
                    string.Empty,
                    []);
            }
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        string ReplaceWithCount(string input, Regex regex, string token)
        {
            return regex.Replace(input, _ =>
            {
                counts[token] = counts.GetValueOrDefault(token) + 1;
                return $"[{token}]";
            });
        }

        var redacted = normalized;
        redacted = ReplaceWithCount(redacted, NonDemoUrlRegex(), "REDACTED_EXTERNAL_URL");
        redacted = ReplaceWithCount(redacted, EmailRegex(), "REDACTED_EMAIL");
        redacted = ReplaceWithCount(redacted, VietnamPhoneRegex(), "REDACTED_PHONE");
        redacted = ReplaceWithCount(redacted, LongDigitAccountOrIdRegex(), "REDACTED_NUMERIC_ID");

        return new RedactionResult(false, null, null, redacted, counts);
    }

    public string SanitizeAuditReason(string rawReason)
    {
        var trimmed = (rawReason ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim();
        if (ExplicitSecretDisclosureRegex().IsMatch(trimmed))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "SENSITIVE_AUDIT_REASON_REJECTED",
                "Ghi chú chứa dữ liệu nhạy cảm",
                "Không được đưa mật khẩu, mã OTP hoặc mã bảo mật vào lý do kiểm toán.");
        }

        var cleaned = NonDemoUrlRegex().Replace(trimmed, "[REDACTED_EXTERNAL_URL]");
        cleaned = EmailRegex().Replace(cleaned, "[REDACTED_EMAIL]");
        cleaned = VietnamPhoneRegex().Replace(cleaned, "[REDACTED_PHONE]");
        cleaned = LongDigitAccountOrIdRegex().Replace(cleaned, "[REDACTED_NUMERIC_ID]");
        return cleaned.Length <= 1000 ? cleaned : cleaned[..1000];
    }

    public IReadOnlyList<VerifiedIdentifierMatch> ExtractVerifiedDemoIdentifiers(
        string redactedText,
        Guid workspaceId,
        string masterHmacSecret)
    {
        var results = new List<VerifiedIdentifierMatch>();
        var secretBytes = Encoding.UTF8.GetBytes(
            string.IsNullOrWhiteSpace(masterHmacSecret)
                ? "DEV_FALLBACK_ONLY_DO_NOT_USE_IN_PROD"
                : masterHmacSecret);
        var workspaceKey = HMACSHA256.HashData(secretBytes, Encoding.UTF8.GetBytes($"ws:{workspaceId:N}"));

        void Collect(Regex regex, string kind, Func<Match, (string normalized, int start, int len, string raw)> selector)
        {
            foreach (Match match in regex.Matches(redactedText))
            {
                if (!match.Success) continue;
                var (normalized, start, len, raw) = selector(match);
                if (start < 0 || start + len > redactedText.Length) continue;

                // Verify exact UTF-16 span against stored redacted text
                var slice = redactedText.Substring(start, len);
                if (!string.Equals(slice, raw, StringComparison.Ordinal)) continue;

                var isExcluded = GenericExcludedIdentifiers.Contains(normalized);
                var hmacBytes = HMACSHA256.HashData(
                    workspaceKey,
                    Encoding.UTF8.GetBytes($"{kind}:{normalized.ToUpperInvariant()}"));
                var hmacHex = Convert.ToHexStringLower(hmacBytes);

                var maskedDisplay = MaskDemoIdentifier(kind, normalized);
                results.Add(new VerifiedIdentifierMatch(
                    kind,
                    raw,
                    maskedDisplay,
                    hmacHex,
                    start,
                    len,
                    isExcluded));
            }
        }

        Collect(DemoAccountRegex(), Persistence.DomainStates.EntityKind.DemoAccount,
            m => (m.Value.ToUpperInvariant(), m.Index, m.Length, m.Value));

        Collect(DemoContactRegex(), Persistence.DomainStates.EntityKind.DemoContact,
            m => (m.Value.ToUpperInvariant(), m.Index, m.Length, m.Value));

        Collect(DemoDomainRegex(), Persistence.DomainStates.EntityKind.DemoDomain,
            m =>
            {
                var domainGroup = m.Groups["domain"];
                return (domainGroup.Value.ToLowerInvariant(), domainGroup.Index, domainGroup.Length, domainGroup.Value);
            });

        return results
            .OrderBy(r => r.SpanStart)
            .ThenBy(r => r.Kind, StringComparer.Ordinal)
            .ToList();
    }

    public static (int Start, int Length)? ResolveUniqueQuoteSpan(string redactedText, string? quote)
    {
        if (string.IsNullOrWhiteSpace(quote) || string.IsNullOrEmpty(redactedText))
        {
            return null;
        }

        var trimmed = quote.Trim();
        if (trimmed.Length < 3 || trimmed.Length > 400)
        {
            return null;
        }

        var firstIdx = redactedText.IndexOf(trimmed, StringComparison.Ordinal);
        if (firstIdx < 0)
        {
            return null;
        }

        // Reject ambiguous quotes that match multiple locations in the redacted source text
        var secondIdx = redactedText.IndexOf(trimmed, firstIdx + 1, StringComparison.Ordinal);
        if (secondIdx >= 0)
        {
            return null;
        }

        return (firstIdx, trimmed.Length);
    }

    public string ComputeExactContentFingerprint(
        string rawInput,
        Guid workspaceId,
        string masterHmacSecret)
    {
        var normalized = Regex.Replace(
            (rawInput ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim(),
            @"\s+",
            " ").ToLowerInvariant();

        var secretBytes = Encoding.UTF8.GetBytes(
            string.IsNullOrWhiteSpace(masterHmacSecret)
                ? "DEV_FALLBACK_ONLY_DO_NOT_USE_IN_PROD"
                : masterHmacSecret);
        var workspaceKey = HMACSHA256.HashData(secretBytes, Encoding.UTF8.GetBytes($"dedup:{workspaceId:N}"));
        var hash = HMACSHA256.HashData(workspaceKey, Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexStringLower(hash);
    }

    public static (Guid Left, Guid Right) CanonicalPair(Guid a, Guid b)
    {
        if (a == b)
        {
            throw new ArgumentException("Evidence pair cannot reference the same report.");
        }

        return a.CompareTo(b) < 0 ? (a, b) : (b, a);
    }

    private static string MaskDemoIdentifier(string kind, string normalized)
    {
        if (kind == Persistence.DomainStates.EntityKind.DemoDomain)
        {
            return normalized.ToLowerInvariant();
        }

        if (normalized.Length <= 16)
        {
            return normalized;
        }

        var prefix = normalized[..Math.Min(15, normalized.Length - 3)];
        var suffix = normalized[^3..];
        return $"{prefix}***{suffix}";
    }

    private static bool PassesLuhn(string digits)
    {
        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var n = digits[i] - '0';
            if (alternate)
            {
                n *= 2;
                if (n > 9) n -= 9;
            }
            sum += n;
            alternate = !alternate;
        }
        return sum > 0 && sum % 10 == 0;
    }
}
