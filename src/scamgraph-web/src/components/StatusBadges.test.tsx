import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { HighlightedSourceText, PatternStateBadge, RiskLevelBadge } from './StatusBadges';

describe('ScamGraph V4 UI Invariants', () => {
  it('never renders an absolute-safety guarantee for no_clear_indicators', () => {
    render(<RiskLevelBadge level="no_clear_indicators" />);
    const chip = screen.getByText(/Chưa rõ dấu hiệu lừa đảo/i);
    expect(chip).toBeInTheDocument();
    expect(screen.queryByText(/an toàn tuyệt đối/i)).not.toBeInTheDocument();
  });

  it('clearly labels draft Pattern Cards as excluded from RAG', () => {
    render(<PatternStateBadge state="draft" />);
    expect(screen.getByText(/Bản nháp · Chưa đưa vào RAG/i)).toBeInTheDocument();
  });

  it('highlights exact UTF-16 source spans inside redacted report text', () => {
    const text = 'Thông báo hoàn tiền và yêu cầu nộp phí trước vào DEMO_ACCOUNT_01.';
    const start = text.indexOf('nộp phí trước');
    render(
      <HighlightedSourceText
        text={text}
        highlights={[{ start, length: 'nộp phí trước'.length, label: 'advance_fee', tone: 'warn' }]}
      />
    );
    const mark = screen.getByText('nộp phí trước');
    expect(mark.tagName.toLowerCase()).toBe('mark');
  });
});
