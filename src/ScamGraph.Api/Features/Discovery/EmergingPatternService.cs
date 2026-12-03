using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Discovery;

public sealed class EmergingPatternService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    ReportClusteringService clusteringService,
    IOptions<AiOptions> aiOptions,
    IOptions<DiscoveryOptions> discoveryOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly DiscoveryOptions _discOpts = discoveryOptions.Value;
    private readonly FeatureFlagsOptions _features = featureFlagsOptions.Value;

    // Internal test seam strictly for exercising workspace reset / concurrent state races during scan
    internal Func<Task>? BeforeScanPersistenceForTesting { get; set; }

    public async Task<DiscoveryScanResponse> ScanWorkspaceAsync(DiscoveryScanRequest? request, CancellationToken ct)
    {
        if (!_features.DiscoveryEnabled)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "FEATURE_DISABLED",
                "Tính năng Discovery chưa được bật",
                "Tính năng Khám phá thủ đoạn mới hiện đang tắt theo cấu hình hệ thống.");
        }

        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        var lookbackDays = request?.LookbackDays ?? _discOpts.DefaultLookbackDays;
        if (lookbackDays < 1 || lookbackDays > _discOpts.MaxLookbackDays)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_DISCOVERY_LOOKBACK",
                "Khoảng thời gian quét không hợp lệ",
                $"lookbackDays phải nằm trong khoảng từ 1 đến {_discOpts.MaxLookbackDays} ngày.");
        }

        using var scanGuard = quotaGuard.AcquireDiscoveryScanSlotAndCheckRateLimit(
            workspaceId,
            _discOpts.MaxScansPer10Minutes);

        var asOf = DateTimeOffset.UtcNow;
        var windowStart = asOf.AddDays(-lookbackDays);
        var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        var embeddingModel = _aiOpts.EmbeddingModel;
        var expectedDim = _aiOpts.EmbeddingDimension;
        var descriptorVersion = _aiOpts.DescriptorVersion;

        // 1. Load & validate active Pattern Cards for novelty comparison
        var coverageSnap = await LoadActiveCardsSnapshotAsync(
            db,
            workspaceId,
            embeddingModel,
            expectedDim,
            descriptorVersion,
            _discOpts.MaxActiveCardsForCoverage,
            isPg,
            ct);

        if (coverageSnap.IsUnavailable)
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DISCOVERY_COVERAGE_UNAVAILABLE",
                "Không thể đối chiếu kho tri thức hiện tại",
                coverageSnap.UnavailableReason ?? "Vector của Pattern Card đang hoạt động bị thiếu hoặc không tương thích cấu hình hiện tại.");
        }

        // 2. Load latest successful analyzed report snapshots within [windowStart, asOf]
        var reportRows = await (
            from rv in db.ReportVectors.AsNoTracking()
            join r in db.Reports.AsNoTracking()
                on new { rv.WorkspaceId, Id = rv.ReportId } equals new { r.WorkspaceId, r.Id }
            join a in db.Analyses.AsNoTracking()
                on new { rv.WorkspaceId, Id = rv.AnalysisId } equals new { a.WorkspaceId, a.Id }
            where rv.WorkspaceId == workspaceId
                  && rv.IsLatestForReport
                  && r.Status == DomainStates.Report.Analyzed
                  && r.CreatedAt >= windowStart
                  && r.CreatedAt <= asOf
                  && a.ReportId == r.Id
                  && !a.InFlight
                  && a.CompletedAt != null
                  && a.ErrorCode == null
                  && a.RiskLevel != null
                  && a.ExtractionJson != null
            select new
            {
                r.Id,
                AnalysisId = a.Id,
                r.SourceTextRedacted,
                r.ContentFingerprint,
                a.DescriptorText,
                a.ExtractionJson,
                a.RiskLevel,
                r.CreatedAt,
                rv.Model,
                rv.Dimension,
                rv.DescriptorVersion,
                rv.Embedding,
                rv.EmbeddingFallbackJson
            }
        ).ToListAsync(ct);

        var snapshots = new List<DiscoveryReportSnapshotInput>(reportRows.Count);
        foreach (var row in reportRows)
        {
            var extraction = JsonSerializer.Deserialize<ExtractionSchemaDto>(row.ExtractionJson!, JsonOpts);
            if (extraction is null) continue;

            // Vectors from mismatched model/dim/descriptor are passed with null vector so clustering counts & skips them cleanly.
            float[]? rawVec = null;
            if (string.Equals(row.Model, embeddingModel, StringComparison.Ordinal) &&
                row.Dimension == expectedDim &&
                string.Equals(row.DescriptorVersion, descriptorVersion, StringComparison.Ordinal))
            {
                rawVec = ExtractVectorArray(row.Embedding, row.EmbeddingFallbackJson, isPg);
            }

            snapshots.Add(new DiscoveryReportSnapshotInput(
                row.Id,
                row.AnalysisId,
                row.SourceTextRedacted,
                row.DescriptorText ?? string.Empty,
                extraction,
                row.RiskLevel!,
                rawVec,
                row.CreatedAt,
                row.ContentFingerprint));
        }

        // 3. Run deterministic clustering & coverage comparison completely OUTSIDE DB lock/transaction
        var clustered = clusteringService.ClusterAndEvaluateCoverage(
            snapshots,
            coverageSnap.CompatibleCards,
            embeddingModel,
            expectedDim,
            descriptorVersion,
            _discOpts,
            ct);

        if (BeforeScanPersistenceForTesting is not null)
        {
            await BeforeScanPersistenceForTesting();
        }

        // 4. Persist atomically under shared workspace row lock + generation/coverage/member snapshot revalidation
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(
            db,
            workspaceId,
            initialGeneration,
            ct,
            "Workspace đã được đặt lại trong khi đang quét Discovery",
            "Kết quả quét từ thế hệ workspace cũ đã bị hủy để đảm bảo cô lập dữ liệu.");

        // Re-verify active cards didn't shift underneath scan
        var recheckCoverage = await LoadActiveCardsSnapshotAsync(
            db,
            workspaceId,
            embeddingModel,
            expectedDim,
            descriptorVersion,
            _discOpts.MaxActiveCardsForCoverage,
            isPg,
            ct);
        if (recheckCoverage.IsUnavailable ||
            !AreVersionSetsEqual(coverageSnap.ActiveVersionPairs, recheckCoverage.ActiveVersionPairs))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DISCOVERY_STALE",
                "Kho tri thức vừa thay đổi trong khi quét",
                "Pattern Card đã duyệt vừa thay đổi trong lúc hệ thống tổng hợp nhóm đề xuất. Vui lòng quét lại.");
        }

        // Re-verify member reports & latest successful vectors/analyses did not shift underneath clustering
        var candidateMemberPairs = clustered.Candidates
            .SelectMany(c => c.Members)
            .GroupBy(m => m.ReportId)
            .ToDictionary(g => g.Key, g => g.First().AnalysisId);
        if (candidateMemberPairs.Count > 0)
        {
            var memberReportIds = candidateMemberPairs.Keys.ToList();
            var liveAnalyzedReportIds = await db.Reports.AsNoTracking()
                .Where(r => r.WorkspaceId == workspaceId && memberReportIds.Contains(r.Id) && r.Status == DomainStates.Report.Analyzed)
                .Select(r => r.Id)
                .ToListAsync(ct);

            var liveVectors = await (
                from rv in db.ReportVectors.AsNoTracking()
                join a in db.Analyses.AsNoTracking()
                    on new { rv.WorkspaceId, Id = rv.AnalysisId } equals new { a.WorkspaceId, a.Id }
                where rv.WorkspaceId == workspaceId
                      && rv.IsLatestForReport
                      && memberReportIds.Contains(rv.ReportId)
                      && !a.InFlight
                      && a.CompletedAt != null
                      && a.ErrorCode == null
                select new
                {
                    rv.ReportId,
                    rv.AnalysisId,
                    rv.Model,
                    rv.Dimension,
                    rv.DescriptorVersion
                })
                .ToDictionaryAsync(x => x.ReportId, ct);

            if (liveAnalyzedReportIds.Count != candidateMemberPairs.Count ||
                candidateMemberPairs.Any(kv =>
                    !liveVectors.TryGetValue(kv.Key, out var liveVec) ||
                    liveVec.AnalysisId != kv.Value ||
                    !string.Equals(liveVec.Model, embeddingModel, StringComparison.Ordinal) ||
                    liveVec.Dimension != expectedDim ||
                    !string.Equals(liveVec.DescriptorVersion, descriptorVersion, StringComparison.Ordinal)))
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "DISCOVERY_STALE",
                    "Báo cáo nguồn vừa thay đổi trong khi quét",
                    "Một hoặc nhiều báo cáo thành viên vừa được phân tích lại trong lúc gom cụm. Vui lòng quét lại.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var candidateFingerprints = clustered.Candidates.Select(c => c.Fingerprint).ToHashSet(StringComparer.Ordinal);

        // Mark pending candidates that are no longer valid under the current snapshot as stale (preserve dismissed/draft_created)
        var oldPending = await db.DiscoveryCandidates
            .Where(c => c.WorkspaceId == workspaceId &&
                        c.WorkspaceGeneration == initialGeneration &&
                        c.Status == DomainStates.DiscoveryCandidateStatus.PendingReview)
            .ToListAsync(ct);

        var staleTransitionCount = 0;
        foreach (var existing in oldPending)
        {
            if (!candidateFingerprints.Contains(existing.Fingerprint))
            {
                existing.Status = DomainStates.DiscoveryCandidateStatus.Stale;
                existing.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();
                existing.UpdatedAt = now;
                staleTransitionCount++;
            }
        }

        var existingByFingerprint = await db.DiscoveryCandidates
            .Where(c => c.WorkspaceId == workspaceId &&
                        c.WorkspaceGeneration == initialGeneration &&
                        candidateFingerprints.Contains(c.Fingerprint))
            .ToDictionaryAsync(c => c.Fingerprint, StringComparer.Ordinal, ct);

        var configSnapshotJson = JsonSerializer.Serialize(new
        {
            _discOpts.AlgorithmVersion,
            _discOpts.MinClusterSize,
            _discOpts.MaxClusterSize,
            _discOpts.IntraClusterThreshold,
            _discOpts.PatternCoverageThreshold,
            _discOpts.MinSuspiciousMembers,
            _discOpts.MinGroundedMembers
        }, JsonOpts);

        var activeVersionsSnapshotJson = JsonSerializer.Serialize(
            coverageSnap.ActiveVersionPairs.Select(p => new { p.PatternId, p.VersionId }),
            JsonOpts);

        var newCandidateCount = 0;
        var existingCandidateCount = 0;
        var resultCandidateIds = new List<Guid>(clustered.Candidates.Count);

        foreach (var cand in clustered.Candidates)
        {
            if (existingByFingerprint.TryGetValue(cand.Fingerprint, out var existing))
            {
                existingCandidateCount++;
                resultCandidateIds.Add(existing.Id);
                continue;
            }

            var candidateId = Guid.NewGuid();
            var entity = new DiscoveryCandidateEntity
            {
                Id = candidateId,
                WorkspaceId = workspaceId,
                WorkspaceGeneration = initialGeneration,
                Fingerprint = cand.Fingerprint,
                Status = DomainStates.DiscoveryCandidateStatus.PendingReview,
                RevisionToken = SessionCookieHelper.GenerateOpaqueToken(),
                Summary = cand.Summary,
                Cohesion = cand.Cohesion,
                MeanSimilarity = cand.MeanSimilarity,
                BestPatternSimilarity = cand.BestPatternSimilarity,
                NoveltyScore = cand.NoveltyScore,
                CoverageStatus = cand.CoverageStatus,
                RepresentativeReportId = cand.RepresentativeReportId,
                BestPatternId = cand.BestPattern?.PatternId,
                BestPatternVersionId = cand.BestPattern?.VersionId,
                Model = embeddingModel,
                DescriptorVersion = descriptorVersion,
                AlgorithmVersion = _discOpts.AlgorithmVersion,
                Dimension = expectedDim,
                ConfigSnapshotJson = configSnapshotJson,
                ActiveVersionsSnapshotJson = activeVersionsSnapshotJson,
                LookbackDays = lookbackDays,
                AsOf = asOf,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.DiscoveryCandidates.Add(entity);
            foreach (var member in cand.Members)
            {
                db.DiscoveryCandidateReports.Add(new DiscoveryCandidateReportEntity
                {
                    WorkspaceId = workspaceId,
                    CandidateId = candidateId,
                    ReportId = member.ReportId,
                    AnalysisId = member.AnalysisId,
                    SimilarityToMedoid = member.SimilarityToMedoid,
                    IsRepresentative = member.IsRepresentative
                });
            }

            newCandidateCount++;
            resultCandidateIds.Add(candidateId);
        }

        if (staleTransitionCount > 0)
        {
            db.AuditEvents.Add(new AuditEventEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                ActorSessionId = sessionContext.SessionId,
                ActorRole = sessionContext.Role,
                Action = "discovery_candidate_stale",
                TargetType = "workspace",
                TargetId = workspaceId,
                Reason = $"Marked {staleTransitionCount} outdated pending discovery candidate(s) as stale during scan.",
                CreatedAt = now
            });
        }

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "discovery_scan_completed",
            TargetType = "workspace",
            TargetId = workspaceId,
            Reason = $"Scanned {clustered.ScannedReportCount}/{clustered.EligibleReportCount} report(s); new={newCandidateCount}, existing={existingCandidateCount}, stale={staleTransitionCount}.",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var scanCoverageStatus = coverageSnap.ActiveCardCount == 0
            ? DomainStates.DiscoveryCoverageStatus.NoActiveCards
            : DomainStates.DiscoveryCoverageStatus.Available;

        return new DiscoveryScanResponse(
            asOf,
            lookbackDays,
            clustered.EligibleReportCount,
            clustered.ScannedReportCount,
            clustered.DuplicateReportCount,
            clustered.SkippedInvalidVectorCount,
            clustered.Truncated,
            coverageSnap.ActiveCardCount,
            coverageSnap.CompatibleCards.Count,
            clustered.CohesiveClusterCount,
            newCandidateCount,
            existingCandidateCount,
            scanCoverageStatus,
            _discOpts.AlgorithmVersion,
            resultCandidateIds);
    }

    internal static async Task<ActiveCardsCoverageSnapshot> LoadActiveCardsSnapshotAsync(
        ScamGraphDbContext db,
        Guid workspaceId,
        string expectedModel,
        int expectedDimension,
        string expectedDescriptorVersion,
        int maxActiveCards,
        bool isPg,
        CancellationToken ct)
    {
        var activeCards = await db.PatternCards.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active)
            .Select(c => new { c.Id, c.Code, c.Title, c.ActiveVersionId })
            .ToListAsync(ct);

        if (activeCards.Count == 0)
        {
            return new ActiveCardsCoverageSnapshot(0, [], [], false, null);
        }

        if (activeCards.Count > maxActiveCards)
        {
            return new ActiveCardsCoverageSnapshot(
                activeCards.Count,
                [],
                [],
                true,
                $"Số lượng Pattern Card đang hoạt động ({activeCards.Count}) vượt giới hạn đối chiếu ({maxActiveCards}).");
        }

        var versionIds = activeCards
            .Where(c => c.ActiveVersionId.HasValue)
            .Select(c => c.ActiveVersionId!.Value)
            .ToList();

        if (versionIds.Count != activeCards.Count)
        {
            return new ActiveCardsCoverageSnapshot(
                activeCards.Count,
                [],
                [],
                true,
                "Một Pattern Card đang hoạt động bị thiếu phiên bản hiệu lực.");
        }

        var versions = await db.PatternVersions.AsNoTracking()
            .Where(v => v.WorkspaceId == workspaceId && versionIds.Contains(v.Id) && v.State == DomainStates.VersionState.Approved)
            .Select(v => new { v.Id, v.VersionNo })
            .ToDictionaryAsync(v => v.Id, ct);

        var vectors = await db.PatternVectors.AsNoTracking()
            .Where(pv => pv.WorkspaceId == workspaceId && versionIds.Contains(pv.VersionId))
            .ToDictionaryAsync(pv => pv.VersionId, ct);

        var compatible = new List<DiscoveryActiveCardInput>(activeCards.Count);
        var versionPairs = new List<(Guid PatternId, Guid VersionId)>(activeCards.Count);

        foreach (var card in activeCards)
        {
            var vid = card.ActiveVersionId!.Value;
            if (!versions.TryGetValue(vid, out var ver) || !vectors.TryGetValue(vid, out var pv))
            {
                return new ActiveCardsCoverageSnapshot(
                    activeCards.Count,
                    [],
                    [],
                    true,
                    $"Thiếu vector embedding cho Pattern Card đang hoạt động ({card.Code}).");
            }

            if (!string.Equals(pv.Model, expectedModel, StringComparison.Ordinal) ||
                pv.Dimension != expectedDimension ||
                !string.Equals(pv.DescriptorVersion, expectedDescriptorVersion, StringComparison.Ordinal))
            {
                return new ActiveCardsCoverageSnapshot(
                    activeCards.Count,
                    [],
                    [],
                    true,
                    $"Vector của Pattern Card {card.Code} không tương thích mô hình/chiều/phiên bản descriptor hiện tại.");
            }

            var rawVec = ExtractVectorArray(pv.Embedding, pv.EmbeddingFallbackJson, isPg);
            if (!ReportClusteringService.TryValidateAndNormalize(rawVec, expectedDimension, out var normalized))
            {
                return new ActiveCardsCoverageSnapshot(
                    activeCards.Count,
                    [],
                    [],
                    true,
                    $"Vector của Pattern Card {card.Code} không hợp lệ (NaN/Infinity/zero-norm).");
            }

            compatible.Add(new DiscoveryActiveCardInput(card.Id, vid, card.Code, card.Title, ver.VersionNo, normalized));
            versionPairs.Add((card.Id, vid));
        }

        versionPairs = versionPairs
            .OrderBy(p => p.PatternId.ToString("D"), StringComparer.Ordinal)
            .ThenBy(p => p.VersionId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        return new ActiveCardsCoverageSnapshot(activeCards.Count, compatible, versionPairs, false, null);
    }

    internal static float[]? ExtractVectorArray(Pgvector.Vector? pgVec, string fallbackJson, bool isPg)
    {
        if (isPg && pgVec is not null)
        {
            return pgVec.ToArray();
        }

        if (string.IsNullOrWhiteSpace(fallbackJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<float[]>(fallbackJson);
        }
        catch
        {
            return null;
        }
    }

    internal static bool AreVersionSetsEqual(
        IReadOnlyList<(Guid PatternId, Guid VersionId)> a,
        IReadOnlyList<(Guid PatternId, Guid VersionId)> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    internal sealed record ActiveCardsCoverageSnapshot(
        int ActiveCardCount,
        List<DiscoveryActiveCardInput> CompatibleCards,
        List<(Guid PatternId, Guid VersionId)> ActiveVersionPairs,
        bool IsUnavailable,
        string? UnavailableReason);
}
