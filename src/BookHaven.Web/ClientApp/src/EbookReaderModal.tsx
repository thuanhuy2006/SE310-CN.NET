import { useEffect, useState } from 'react';

export type EbookChapter = {
  number: number;
  title: string;
  locked: boolean;
  paragraphs: string[];
};

export type EbookReaderData = {
  skuId: number;
  title: string;
  author: string;
  publisher: string;
  category: string;
  skuName: string;
  priceVnd: number;
  hasFullAccess: boolean;
  totalChapters: number;
  chapters: EbookChapter[];
  watermark?: string | null;
  offlineLeaseExpiresAt?: string | null;
};

const vnd = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });

type SavedProgress = { chapterIndex: number; bookmarks: number[] };

function readProgress(skuId: number): SavedProgress {
  try {
    const raw = window.localStorage.getItem(`foliom-ebook-${skuId}`);
    if (!raw) return { chapterIndex: 0, bookmarks: [] };
    const parsed = JSON.parse(raw) as Partial<SavedProgress>;
    return {
      chapterIndex: typeof parsed.chapterIndex === 'number' ? parsed.chapterIndex : 0,
      bookmarks: Array.isArray(parsed.bookmarks) ? parsed.bookmarks.filter(n => typeof n === 'number') : [],
    };
  } catch {
    return { chapterIndex: 0, bookmarks: [] };
  }
}

export function getSavedProgressPercent(skuId: number, totalChapters = 4): number {
  const saved = readProgress(skuId);
  if (saved.chapterIndex <= 0 && saved.bookmarks.length === 0) return 0;
  return Math.min(100, Math.round(((saved.chapterIndex + 1) / Math.max(1, totalChapters)) * 100));
}

export function EbookReaderModal({
  data,
  readingOffline = false,
  canBuy,
  isGuest,
  loginUrl,
  onClose,
  onBuyEbook,
}: {
  data: EbookReaderData;
  readingOffline?: boolean;
  canBuy: boolean;
  isGuest: boolean;
  loginUrl: string;
  onClose: () => void;
  onBuyEbook: () => void;
}) {
  const initial = readProgress(data.skuId);
  const safeInitialIdx = Math.max(
    0,
    Math.min(
      data.chapters.length - 1,
      data.chapters[initial.chapterIndex]?.locked ? 0 : initial.chapterIndex
    )
  );

  const [chapterIdx, setChapterIdx] = useState(safeInitialIdx);
  const [bookmarks, setBookmarks] = useState<number[]>(initial.bookmarks);
  const [fontSize, setFontSize] = useState<'sm' | 'md' | 'lg'>('md');
  const [theme, setTheme] = useState<'obsidian' | 'sepia' | 'paper'>('obsidian');

  const activeChapter = data.chapters[chapterIdx] ?? data.chapters[0];
  const isBookmarked = activeChapter ? bookmarks.includes(activeChapter.number) : false;

  useEffect(() => {
    try {
      window.localStorage.setItem(
        `foliom-ebook-${data.skuId}`,
        JSON.stringify({ chapterIndex: chapterIdx, bookmarks })
      );
    } catch {
      // ignore storage quota errors
    }
  }, [data.skuId, chapterIdx, bookmarks]);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
      if ((event.ctrlKey || event.metaKey) && ['p', 's', 'c'].includes(event.key.toLowerCase())) {
        event.preventDefault();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  function toggleBookmark() {
    if (!activeChapter) return;
    setBookmarks(prev =>
      prev.includes(activeChapter.number)
        ? prev.filter(n => n !== activeChapter.number)
        : [...prev, activeChapter.number]
    );
  }

  const nextChapter = data.chapters[chapterIdx + 1];
  const canGoNext = Boolean(nextChapter && !nextChapter.locked);
  const progressPct = Math.round(((chapterIdx + 1) / Math.max(1, data.totalChapters)) * 100);
  const watermarkText = data.watermark || 'BookHaven Protected Edition';

  return (
    <div
      className="reader-backdrop"
      role="dialog"
      aria-modal="true"
      aria-label={`Trình đọc Ebook: ${data.title}`}
      onClick={event => {
        if (event.target === event.currentTarget) onClose();
      }}
    >
      <div
        className={`reader-window reader-protected reader-theme--${theme}`}
        onContextMenu={event => event.preventDefault()}
        onCopy={event => event.preventDefault()}
      >
        {/* Top Toolbar */}
        <header className="reader-toolbar">
          <div className="reader-title-group">
            <div className="reader-badge-row">
              <span className="reader-badge">
                {data.hasFullAccess ? 'Ấn bản Ebook đầy đủ' : 'Bản đọc thử miễn phí'}
              </span>
              {readingOffline && (
                <span className="reader-offline-pill">Ngoại tuyến · Mã hóa AES-GCM</span>
              )}
            </div>
            <h2>{data.title}</h2>
            <p className="reader-sub">{data.author} · {data.publisher}</p>
          </div>

          <div className="reader-controls">
            <div className="reader-segmented" role="group" aria-label="Cỡ chữ">
              <button type="button" className={fontSize === 'sm' ? 'is-active' : ''} onClick={() => setFontSize('sm')}>A-</button>
              <button type="button" className={fontSize === 'md' ? 'is-active' : ''} onClick={() => setFontSize('md')}>A</button>
              <button type="button" className={fontSize === 'lg' ? 'is-active' : ''} onClick={() => setFontSize('lg')}>A+</button>
            </div>

            <div className="reader-segmented" role="group" aria-label="Chế độ màu nền">
              <button type="button" className={theme === 'obsidian' ? 'is-active' : ''} onClick={() => setTheme('obsidian')}>Tối</button>
              <button type="button" className={theme === 'sepia' ? 'is-active' : ''} onClick={() => setTheme('sepia')}>Sepia</button>
              <button type="button" className={theme === 'paper' ? 'is-active' : ''} onClick={() => setTheme('paper')}>Sáng</button>
            </div>

            <button
              type="button"
              className={`reader-tool-btn ${isBookmarked ? 'is-bookmarked' : ''}`}
              onClick={toggleBookmark}
              aria-pressed={isBookmarked}
            >
              {isBookmarked ? '★ Đã đánh dấu' : '☆ Đánh dấu'}
            </button>

            <button type="button" className="reader-close-btn" onClick={onClose} aria-label="Đóng trình đọc">
              ✕
            </button>
          </div>
        </header>

        {/* Body: Sidebar TOC + Main Reading Canvas */}
        <div className="reader-body">
          <aside className="reader-toc" aria-label="Mục lục chương">
            <p className="reader-toc-heading">Mục lục ({data.totalChapters} chương)</p>
            <div className="reader-toc-list">
              {data.chapters.map((chapter, idx) => (
                <button
                  key={chapter.number}
                  type="button"
                  disabled={chapter.locked}
                  className={`reader-toc-item ${idx === chapterIdx ? 'is-active' : ''} ${chapter.locked ? 'is-locked' : ''}`}
                  onClick={() => setChapterIdx(idx)}
                >
                  <span>{chapter.title}</span>
                  {bookmarks.includes(chapter.number) && <small className="toc-mark">★ Đã đánh dấu</small>}
                  {chapter.locked && <small>Mua Ebook để mở khóa</small>}
                </button>
              ))}
            </div>
          </aside>

          <article className={`reader-canvas reader-size--${fontSize}`}>
            {/* Subtle anti-leak watermark overlay */}
            <div className="reader-watermark-layer" aria-hidden="true">
              <span>{watermarkText}</span>
              <span>{watermarkText}</span>
              <span>{watermarkText}</span>
            </div>

            <div className="reader-prose">
              <p className="reader-chapter-meta">
                {data.author} · Chương {activeChapter.number} / {data.totalChapters}
              </p>
              <h3>{activeChapter.title}</h3>
              <div className="reader-paragraphs">
                {activeChapter.paragraphs.map((paragraph, idx) => (
                  <p key={idx}>{paragraph}</p>
                ))}
              </div>

              {!data.hasFullAccess && (
                <div className="reader-upsell">
                  <div>
                    <p className="reader-upsell-eyebrow">Bạn đang xem bản đọc thử miễn phí</p>
                    <p className="reader-upsell-copy">
                      Mua và thanh toán Ebook để mở khóa trọn vẹn {data.totalChapters} chương và lưu đọc ngoại tuyến mã hóa.
                    </p>
                  </div>
                  {canBuy ? (
                    <button type="button" className="pill primary" onClick={onBuyEbook}>
                      Mua Ebook · {vnd.format(data.priceVnd)}
                    </button>
                  ) : isGuest ? (
                    <a className="pill primary" href={loginUrl}>
                      Đăng nhập để mua ({vnd.format(data.priceVnd)})
                    </a>
                  ) : null}
                </div>
              )}
            </div>
          </article>
        </div>

        {/* Footer Chapter Navigation */}
        <footer className="reader-footer">
          <button
            type="button"
            className="reader-nav-btn"
            disabled={chapterIdx === 0}
            onClick={() => setChapterIdx(i => Math.max(0, i - 1))}
          >
            ‹ Chương trước
          </button>

          <span className="reader-progress">
            Tiến độ đọc: {progressPct}%{data.watermark ? ` · Bản quyền: ${data.watermark}` : ''}
          </span>

          <button
            type="button"
            className="reader-nav-btn"
            disabled={!canGoNext}
            onClick={() => setChapterIdx(i => i + 1)}
          >
            Chương tiếp ›
          </button>
        </footer>
      </div>
    </div>
  );
}
