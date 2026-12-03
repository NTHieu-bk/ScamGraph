import { useCallback, useEffect, useState } from 'react';
import { Alert, Grid2 as Grid, Stack } from '@mui/material';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { apiClient } from '../api/client';
import type {
  DiscoveryCandidateDetail,
  DiscoveryCandidateListItem,
  DiscoveryScanResponse,
} from '../api/types';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';
import { ScanControls, type DiscoveryFilterStatus } from '../features/discovery/ScanControls';
import { CandidateList } from '../features/discovery/CandidateList';
import { CandidateDetail } from '../features/discovery/CandidateDetail';
import { ReviewActions } from '../features/discovery/ReviewActions';

const VALID_DISCOVERY_FILTERS: ReadonlySet<string> = new Set([
  'pending_review',
  'draft_created',
  'dismissed',
  'stale',
]);

export function DiscoveryPage() {
  const { session, sessionVersion } = useSession();
  const guided = useGuidedJourney();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const initialStatusParam = searchParams.get('status') ?? '';
  const initialStatus: DiscoveryFilterStatus = VALID_DISCOVERY_FILTERS.has(initialStatusParam)
    ? (initialStatusParam as DiscoveryFilterStatus)
    : '';

  const [lookbackDays, setLookbackDays] = useState(7);
  const [statusFilter, setStatusFilter] = useState<DiscoveryFilterStatus>(initialStatus);
  const [items, setItems] = useState<DiscoveryCandidateListItem[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loadingList, setLoadingList] = useState(false);

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<DiscoveryCandidateDetail | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);

  const [scanning, setScanning] = useState(false);
  const [hasScannedOnce, setHasScannedOnce] = useState(false);
  const [lastScan, setLastScan] = useState<DiscoveryScanResponse | null>(null);

  const [submittingAction, setSubmittingAction] = useState(false);
  const [pageError, setPageError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const canQuery =
    session?.role === 'analyst' && (session.features?.discoveryEnabled ?? false);

  const loadCandidates = useCallback(
    async (preferredId?: string | null) => {
      if (!canQuery) return;
      setLoadingList(true);
      setPageError(null);
      try {
        const res = await apiClient.listDiscoveryCandidates(statusFilter || undefined, 1, 20);
        setItems(res.items);
        setTotalCount(res.totalCount);

        const nextSelected =
          preferredId && res.items.some((x) => x.id === preferredId)
            ? preferredId
            : res.items[0]?.id ?? null;
        setSelectedId(nextSelected);
        if (!nextSelected) {
          setDetail(null);
        }
      } catch (err) {
        setPageError(
          err instanceof Error ? err.message : 'Không thể tải danh sách đề xuất Discovery.'
        );
      } finally {
        setLoadingList(false);
      }
    },
    [canQuery, statusFilter]
  );

  useEffect(() => {
    setLastScan(null);
    setHasScannedOnce(false);
    setDetail(null);
    setSelectedId(null);
    void loadCandidates();
  }, [sessionVersion, statusFilter, loadCandidates]);

  useEffect(() => {
    if (!canQuery || !selectedId) {
      setDetail(null);
      return;
    }
    let cancelled = false;
    setLoadingDetail(true);
    setActionError(null);
    apiClient
      .getDiscoveryCandidateDetail(selectedId)
      .then((d) => {
        if (!cancelled) {
          setDetail(d);
          guided.markMilestone('evidenceReviewed');
        }
      })
      .catch((err) => {
        if (!cancelled) {
          setPageError(err instanceof Error ? err.message : 'Không thể tải chi tiết đề xuất.');
        }
      })
      .finally(() => {
        if (!cancelled) setLoadingDetail(false);
      });

    return () => {
      cancelled = true;
    };
  }, [canQuery, selectedId, sessionVersion]);

  const handleScan = async () => {
    setScanning(true);
    setPageError(null);
    setActionError(null);
    try {
      const scanRes = await apiClient.scanDiscovery(lookbackDays);
      setLastScan(scanRes);
      setHasScannedOnce(true);
      guided.markMilestone('discoveryScanned');
      await loadCandidates(scanRes.candidateIds[0] ?? null);
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Không thể thực hiện quét Discovery.');
    } finally {
      setScanning(false);
    }
  };

  const handleCreateDraft = async (reviewConfirmed: boolean, reason: string) => {
    if (!detail) return;
    setSubmittingAction(true);
    setActionError(null);
    try {
      const created = await apiClient.createDraftFromDiscoveryCandidate(
        detail.id,
        detail.revisionToken,
        reviewConfirmed,
        reason
      );
      guided.markMilestone('draftCreated');
      navigate(`/patterns?selected=${created.patternId}`);
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Không thể tạo bản nháp từ đề xuất.');
    } finally {
      setSubmittingAction(false);
    }
  };

  const handleDismiss = async (reason: string) => {
    if (!detail) return;
    setSubmittingAction(true);
    setActionError(null);
    try {
      const updated = await apiClient.dismissDiscoveryCandidate(
        detail.id,
        detail.revisionToken,
        reason
      );
      setDetail(updated);
      await loadCandidates(updated.id);
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Không thể bỏ qua đề xuất.');
    } finally {
      setSubmittingAction(false);
    }
  };

  return (
    <Stack spacing={2.25}>
      <ScanControls
        lookbackDays={lookbackDays}
        onLookbackChange={setLookbackDays}
        statusFilter={statusFilter}
        onStatusFilterChange={(next) => {
          setStatusFilter(next);
          if (next) {
            setSearchParams({ status: next });
          } else {
            setSearchParams({});
          }
        }}
        scanning={scanning}
        onScan={() => void handleScan()}
        lastScan={lastScan}
      />

      {pageError && <Alert severity="error">{pageError}</Alert>}

      <Grid container spacing={2.25} alignItems="flex-start">
        <Grid size={{ xs: 12, md: 5, lg: 4.5 }}>
          <CandidateList
            items={items}
            totalCount={totalCount}
            loading={loadingList}
            selectedId={selectedId}
            hasScannedOnce={hasScannedOnce}
            loadingSampleCase={guided.starting}
            onLoadSampleCase={() =>
              void guided.startGuidedDemo(() => {
                void handleScan();
              })
            }
            onSelect={(id) => {
              setSelectedId(id);
              setActionError(null);
            }}
          />
        </Grid>

        <Grid size={{ xs: 12, md: 7, lg: 7.5 }}>
          <CandidateDetail
            detail={detail}
            loading={loadingDetail}
            scanning={scanning}
            onRescan={() => void handleScan()}
            reviewActionsNode={
              detail && detail.status === 'pending_review' ? (
                <ReviewActions
                  disabled={detail.isStale}
                  submitting={submittingAction}
                  error={actionError}
                  onCreateDraft={handleCreateDraft}
                  onDismiss={handleDismiss}
                />
              ) : undefined
            }
          />
        </Grid>
      </Grid>
    </Stack>
  );
}
