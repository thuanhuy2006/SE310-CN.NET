import { useEffect, useMemo, useState } from 'react';
import { EbookReaderModal, EbookReaderData, getSavedProgressPercent } from './EbookReaderModal';
import {
  clearOfflineVault,
  formatLeaseRemaining,
  isOfflineVaultSupported,
  listOfflineBooks,
  OfflineBookSummary,
  readOfflineBook,
  reconcileOfflineBooks,
  removeOfflineBook,
  saveBookOffline,
} from './offlineVault';

type Edition = { author: string; publisher: string; description: string; coverUrl: string; sourceUrl: string };
type Book = { skuId: number; title: string; category: string; skuName: string; format: string; priceVnd: number; available: boolean; edition: Edition | null };
type LibraryItem = { skuId: number; title: string; category: string; skuName: string; orderCode: string; purchasedAt: string; edition: Edition | null };
type CartItem = { id: number; title: string; skuName: string; format: string; quantity: number; lineTotalVnd: number; canBuy: boolean; isSelected: boolean };
type Cart = { items: CartItem[]; totalVnd: number; canCheckout: boolean; csrfHeader: string; csrfToken: string; maxQuantity: number };
type Load<T> = { state: 'loading' } | { state: 'ready'; data: T } | { state: 'error'; message: string } | { state: 'guest' } | { state: 'forbidden' };

const loginUrl = '/Identity/Account/Login?returnUrl=%2Fshop%2F';
const vnd = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });

const ACCENT_PALETTE = [
  { glow: '#d4af37', from: '#1b2432', to: '#0b0f17' },
  { glow: '#e08b55', from: '#2e1d16', to: '#140c09' },
  { glow: '#7aa6c2', from: '#172733', to: '#0b131a' },
  { glow: '#c292b8', from: '#2b1b2b', to: '#130b14' },
  { glow: '#79b48f', from: '#162920', to: '#0a140f' },
];

function accentFor(skuId: number) {
  return ACCENT_PALETTE[Math.abs(skuId) % ACCENT_PALETTE.length];
}

async function request<T>(path: string, options?: RequestInit): Promise<Load<T>> {
  try {
    const response = await fetch(`/api/shop/${path}`, { credentials: 'same-origin', cache: 'no-store', ...options });
    if (response.status === 401) return { state: 'guest' };
    if (response.status === 403) return { state: 'forbidden' };
    if (response.ok) return { state: 'ready', data: await response.json() as T };
    const problem = await response.json().catch(() => null);
    return { state: 'error', message: problem?.detail ?? (response.status === 400 ? 'Yêu cầu không hợp lệ. Tải lại trang và thử lại.' : 'Không thể xử lý yêu cầu. Vui lòng thử lại.') };
  } catch {
    return { state: 'error', message: 'Không kết nối được BookHaven. Vui lòng thử lại.' };
  }
}

function BookCover3D({
  skuId,
  title,
  category,
  edition,
  available = true,
  size = 'shelf',
  tilted = true,
  decorative = false,
}: {
  skuId: number;
  title: string;
  category: string;
  edition: Edition | null;
  available?: boolean;
  size?: 'shelf' | 'hero' | 'detail';
  tilted?: boolean;
  decorative?: boolean;
}) {
  const [failed, setFailed] = useState(false);
  const palette = accentFor(skuId);
  const hasImage = Boolean(edition?.coverUrl) && !failed;

  return (
    <div className="book-shelf-stage">
      <div
        className={`book-3d book-3d--${size} ${tilted ? 'book-3d-tilt' : ''}`}
        style={{
          ['--book-from' as string]: palette.from,
          ['--book-to' as string]: palette.to,
          ['--book-accent' as string]: palette.glow,
        }}
      >
        <div className="book-3d-spine" aria-hidden="true" />
        <div className="book-3d-front">
          <div className="book-3d-groove" aria-hidden="true" />
          {hasImage && edition ? (
            <img
              src={edition.coverUrl}
              width={400}
              height={600}
              alt={decorative ? '' : `Bìa ${title}`}
              loading={size === 'shelf' ? 'lazy' : 'eager'}
              decoding="async"
              onError={() => setFailed(true)}
            />
          ) : (
            <div className="book-3d-fallback" aria-hidden={decorative || undefined}>
              <span className="book-3d-frame" aria-hidden="true" />
              <span className="book-3d-ornament">BookHaven Edition</span>
              <strong className="book-3d-title">{title}</strong>
              <span className="book-3d-divider" aria-hidden="true" />
              <span className="book-3d-author">{edition?.author ?? category}</span>
            </div>
          )}
          {!available && (
            <div className="book-3d-oos">
              <span>Hết hàng</span>
            </div>
          )}
        </div>
        <div className="book-3d-pages" aria-hidden="true" />
      </div>
    </div>
  );
}

export function BuyerShop() {
  const [catalog, setCatalog] = useState<Load<Book[]>>({ state: 'loading' });
  const [cartState, setCart] = useState<Load<Cart>>({ state: 'loading' });
  const [libraryState, setLibrary] = useState<Load<LibraryItem[]>>({ state: 'loading' });
  const [offlineBooks, setOfflineBooks] = useState<OfflineBookSummary[]>([]);
  const [isOnline, setIsOnline] = useState<boolean>(() => (typeof navigator === 'undefined' ? true : navigator.onLine));
  const [savingOfflineSkuId, setSavingOfflineSkuId] = useState<number | null>(null);
  const [selected, setSelected] = useState('');
  const [query, setQuery] = useState('');
  const [heroIndex, setHeroIndex] = useState(0);
  const [view, setView] = useState<'shop' | 'library'>(() => (typeof navigator !== 'undefined' && !navigator.onLine ? 'library' : 'shop'));
  const [detailSkuId, setDetailSkuId] = useState<number | null>(null);
  const [detailQty, setDetailQty] = useState(1);
  const [readerState, setReaderState] = useState<{ data: EbookReaderData; offline: boolean } | null>(null);
  const [readerLoading, setReaderLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<{ message: string; error: boolean }>();

  const books = catalog.state === 'ready' ? catalog.data : undefined;
  const cart = cartState.state === 'ready' ? cartState.data : undefined;
  const library = libraryState.state === 'ready' ? libraryState.data : undefined;

  const offlineMap = useMemo(() => new Map(offlineBooks.map(item => [item.skuId, item])), [offlineBooks]);
  const ownedEbookIds = useMemo(() => {
    const ids = new Set(library?.map(item => item.skuId) ?? []);
    if (!isOnline) offlineBooks.forEach(item => { if (!item.isExpired) ids.add(item.skuId); });
    return ids;
  }, [library, offlineBooks, isOnline]);

  const categories = useMemo(() => [...new Set(books?.map(book => book.category) ?? [])], [books]);
  const category = categories.includes(selected) ? selected : '';

  const visibleBooks = useMemo(() => {
    const q = query.trim().toLowerCase();
    return books?.filter(book => {
      if (category && book.category !== category) return false;
      if (!q) return true;
      return (
        book.title.toLowerCase().includes(q) ||
        book.category.toLowerCase().includes(q) ||
        book.skuName.toLowerCase().includes(q) ||
        (book.edition?.author.toLowerCase().includes(q) ?? false)
      );
    });
  }, [books, category, query]);

  const featured = useMemo(() => {
    if (!books?.length) return [];
    const verified = books.filter(book => book.edition);
    return (verified.length ? verified : books).slice(0, 6);
  }, [books]);

  const heroBook = featured.length ? featured[heroIndex % featured.length] : undefined;
  const activeBook = useMemo(
    () => (detailSkuId !== null ? books?.find(book => book.skuId === detailSkuId) ?? null : null),
    [books, detailSkuId]
  );
  const activeVariants = useMemo(
    () => (activeBook && books ? books.filter(book => book.title === activeBook.title) : []),
    [activeBook, books]
  );
  const activeEbookSku = useMemo(
    () => activeVariants.find(v => v.format === 'Ebook') ?? (activeBook?.format === 'Ebook' ? activeBook : null),
    [activeBook, activeVariants]
  );
  const relatedBooks = useMemo(() => {
    if (!activeBook || !books) return [];
    const sameCategory = books.filter(b => b.title !== activeBook.title && b.category === activeBook.category);
    const others = books.filter(b => b.title !== activeBook.title && b.category !== activeBook.category);
    return [...sameCategory, ...others].slice(0, 4);
  }, [activeBook, books]);

  const cartCount = cart?.items.reduce((sum, item) => sum + item.quantity, 0) ?? 0;
  const libraryCount = library ? library.length : offlineBooks.length;

  useEffect(() => {
    const onOnline = () => setIsOnline(true);
    const onOffline = () => {
      setIsOnline(false);
      setView('library');
      setDetailSkuId(null);
    };
    window.addEventListener('online', onOnline);
    window.addEventListener('offline', onOffline);
    return () => {
      window.removeEventListener('online', onOnline);
      window.removeEventListener('offline', onOffline);
    };
  }, []);

  useEffect(() => {
    void listOfflineBooks().then(setOfflineBooks);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    const options = { signal: controller.signal };
    void request<Book[]>('catalog', options).then(result => { if (!options.signal.aborted) setCatalog(result); });
    void request<Cart>('cart', options).then(result => { if (!options.signal.aborted) setCart(result); });
    void request<LibraryItem[]>('library', options).then(result => {
      if (options.signal.aborted) return;
      setLibrary(result);
      if (result.state === 'guest') {
        void clearOfflineVault().then(() => setOfflineBooks([]));
      } else if (result.state === 'ready') {
        const owned = new Set(result.data.map(item => item.skuId));
        void reconcileOfflineBooks(owned).then(setOfflineBooks);
      }
    });
    return () => controller.abort();
  }, [isOnline]);

  useEffect(() => {
    if (!feedback) return;
    const timer = window.setTimeout(() => setFeedback(undefined), 4200);
    return () => window.clearTimeout(timer);
  }, [feedback]);

  useEffect(() => {
    if (detailSkuId === null || readerState !== null) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setDetailSkuId(null);
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [detailSkuId, readerState]);

  function openBookDetail(skuId: number) {
    setView('shop');
    setDetailSkuId(skuId);
    setDetailQty(1);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  function showShopHome() {
    setView('shop');
    setDetailSkuId(null);
  }

  function showLibrary() {
    setView('library');
    setDetailSkuId(null);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  async function handleSaveOffline(item: LibraryItem) {
    if (savingOfflineSkuId !== null) return;
    setSavingOfflineSkuId(item.skuId);
    try {
      const result = await request<EbookReaderData>(`ebooks/${item.skuId}`);
      if (result.state !== 'ready' || !result.data.hasFullAccess) {
        setFeedback({ message: 'Không thể xác thực bản quyền Ebook để lưu ngoại tuyến.', error: true });
        return;
      }
      await saveBookOffline(result.data, item.orderCode, item.edition);
      setOfflineBooks(await listOfflineBooks());
      setFeedback({ message: `Đã mã hóa & lưu "${item.title}" để đọc ngoại tuyến (hạn 14 ngày).`, error: false });
    } catch (err) {
      setFeedback({ message: err instanceof Error ? err.message : 'Không thể lưu bản đọc ngoại tuyến.', error: true });
    } finally {
      setSavingOfflineSkuId(null);
    }
  }

  async function handleRemoveOffline(skuId: number, title: string) {
    await removeOfflineBook(skuId);
    setOfflineBooks(await listOfflineBooks());
    setFeedback({ message: `Đã xóa bản đọc ngoại tuyến của "${title}" khỏi thiết bị.`, error: false });
  }

  async function openReader(skuId: number) {
    if (readerLoading) return;
    setReaderLoading(true);
    try {
      if (isOnline) {
        const result = await request<EbookReaderData>(`ebooks/${skuId}`);
        if (result.state === 'ready') {
          setReaderState({ data: result.data, offline: false });
          return;
        }
      }

      // Offline fallback: decrypt from IndexedDB AES-GCM vault
      const cached = await readOfflineBook(skuId);
      if (cached.status === 'ok') {
        setReaderState({ data: cached.data, offline: true });
      } else if (cached.status === 'expired') {
        setFeedback({ message: 'Bản đọc ngoại tuyến đã hết hạn 14 ngày. Vui lòng kết nối mạng để gia hạn quyền đọc.', error: true });
      } else {
        setFeedback({ message: 'Đang ngoại tuyến và cuốn sách này chưa được lưu vào kho mã hóa trên thiết bị.', error: true });
      }
    } catch {
      setFeedback({ message: 'Không thể giải mã bản đọc ngoại tuyến. Vui lòng kết nối mạng và lưu lại.', error: true });
    } finally {
      setReaderLoading(false);
    }
  }

  async function changeCart(path: string, method: string, message: string, body?: object) {
    if (!cart || busy) return;
    setBusy(true);
    setFeedback(undefined);
    const result = await request<Cart>(path, {
      method,
      headers: { [cart.csrfHeader]: cart.csrfToken, ...(body ? { 'Content-Type': 'application/json' } : {}) },
      body: body && JSON.stringify(body),
    });
    if (result.state === 'error') setFeedback({ message: result.message, error: true });
    else {
      setCart(result);
      if (result.state === 'ready') setFeedback({ message, error: false });
      else setFeedback({ message: 'Không còn quyền cập nhật giỏ hàng.', error: true });
    }
    setBusy(false);
  }

  const cartPanel = (
    <section id="gio-hang" className="panel spatial-card cart" aria-labelledby="cart-title">
      <p className="eyebrow">Mua sắm</p>
      <h2 id="cart-title">Giỏ hàng</h2>
      {!isOnline ? (
        <p className="empty-state">Đang ở chế độ ngoại tuyến. Kết nối mạng để xem hoặc cập nhật giỏ hàng.</p>
      ) : cartState.state === 'loading' ? <p role="status" className="muted-copy">Đang tải giỏ hàng…</p> : cartState.state === 'guest' ? (
        <p className="empty-state"><a href={loginUrl}>Đăng nhập</a> để xem giỏ hàng.</p>
      ) : cartState.state === 'forbidden' ? <p className="empty-state">Giỏ hàng chỉ dành cho tài khoản người mua.</p>
        : cartState.state === 'error' ? <p role="alert">{cartState.message}</p> : cart?.items.length ? (
        <ul className="cart-items">
          {cart.items.map(item => (
            <li key={item.id}>
              <div className="cart-line-title">
                <strong>{item.title}</strong>
                <span className="cart-line-sku">{item.skuName}</span>
                {!item.canBuy && <p className="cart-line-warn">Không đủ hàng hoặc đã ngừng bán.</p>}
              </div>
              <strong className="amount">{vnd.format(item.lineTotalVnd)}</strong>
              <div className="line-actions">
                <label><input type="checkbox" checked={item.isSelected} disabled={busy} aria-label={`Chọn ${item.title} (${item.skuName})`}
                  onChange={event => void changeCart('cart/selection', 'PUT', 'Đã cập nhật món được chọn.', {
                    itemIds: cart.items.filter(line => line.id === item.id ? event.target.checked : line.isSelected).map(line => line.id),
                  })} /> Chọn</label>
                {item.format === 'Ebook' ? <span>SL: {item.quantity}</span> : (
                  <form onSubmit={event => {
                    event.preventDefault();
                    const quantity = Number(new FormData(event.currentTarget).get('quantity'));
                    if (quantity !== item.quantity) void changeCart(`cart/items/${item.id}`, 'PATCH', 'Đã cập nhật số lượng.', { quantity });
                  }}>
                    <label>SL <input type="number" name="quantity" min={1} max={cart.maxQuantity} step={1} required
                      aria-label={`Số lượng ${item.title} (${item.skuName})`} key={`${item.quantity}:${busy}`}
                      defaultValue={item.quantity} disabled={busy} /></label>
                    <button className="pill compact" type="submit" disabled={busy} aria-label={`Lưu số lượng ${item.title} (${item.skuName})`}>Lưu</button>
                  </form>
                )}
                <button type="button" className="pill compact" disabled={busy} aria-label={`Bỏ ${item.title} (${item.skuName}) khỏi giỏ`}
                  onClick={() => void changeCart(`cart/items/${item.id}`, 'DELETE', 'Đã bỏ sản phẩm khỏi giỏ.')}>Bỏ</button>
              </div>
            </li>
          ))}
        </ul>
      ) : <p className="empty-state">Giỏ hàng đang trống.</p>}
      {cart && isOnline && <p className="cart-total">Tạm tính món đã chọn <strong className="amount">{vnd.format(cart.totalVnd)}</strong></p>}
      {cart?.items.length && !cart.canCheckout && isOnline ? <p className="cart-hint">Chọn ít nhất một món còn mua được và bỏ chọn các món báo lỗi để thanh toán.</p> : null}
      {busy && <p role="status" className="muted-copy">Đang cập nhật giỏ hàng…</p>}
      {cart && isOnline && <div className="cart-actions">
        <a className="pill glass" href="/Buyer/Cart">Mở giỏ BookHaven</a>
        {cart.canCheckout && !busy && <a className="pill primary" href="/Buyer/Checkout">Thanh toán</a>}
      </div>}
    </section>
  );

  const displayOfflineOnly = !isOnline || libraryState.state === 'error';

  return (
    <div className="spatial-stage">
      <a className="skip-link" href="#noi-dung">Đến nội dung chính</a>

      {/* Floating Top Spatial Bar */}
      <div className="spatial-topbar" role="region" aria-label="Thanh không gian BookHaven">
        <div className="spatial-dock spatial-address-pill">
          <span className={`spatial-dot ${isOnline ? '' : 'is-offline'}`} aria-hidden="true" />
          <span className="spatial-domain">
            {isOnline ? 'foliom.bookhaven.vn' : 'Ngoại tuyến · Kho mã hóa AES-GCM'}
          </span>
          <div className="spatial-role-links">
            <a className="is-active" href={import.meta.env.BASE_URL} onClick={event => { event.preventDefault(); showShopHome(); }}>Cửa hàng</a>
            <a href="/Seller/Home">Seller Center</a>
            <a href="/Admin/Home">Admin Portal</a>
          </div>
        </div>
      </div>

      {/* Main Spatial Workspace: Floating Left Vertical Dock + Frosted Glass Window */}
      <div className="spatial-workspace">
        <aside className="spatial-dock spatial-left-dock" aria-label="Thanh truy cập nhanh">
          <a
            className={`dock-btn ${view === 'shop' && !activeBook ? 'is-active' : ''}`}
            href="#noi-dung"
            title="Khám phá / Trang chủ"
            aria-label="Khám phá"
            onClick={() => showShopHome()}
          >
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 10.5 12 3l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6.5h-5V21H4a1 1 0 0 1-1-1z" /></svg>
          </a>
          <button
            type="button"
            className={`dock-btn ${view === 'library' ? 'is-active' : ''}`}
            title={`Tủ sách Ebook (${libraryCount})`}
            aria-label={`Tủ sách Ebook (${libraryCount})`}
            onClick={showLibrary}
          >
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H11v18H6.5A2.5 2.5 0 0 1 4 18.5zM20 5.5A2.5 2.5 0 0 0 17.5 3H13v18h4.5a2.5 2.5 0 0 0 2.5-2.5z" /></svg>
            {libraryCount > 0 && <span className="dock-indicator" aria-hidden="true" />}
          </button>
          <a className="dock-btn" href="#gio-hang" title={`Giỏ hàng (${cartCount})`} aria-label={`Giỏ hàng (${cartCount})`}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 8h12l-1 12H7L6 8zm3-1a3 3 0 1 1 6 0" /></svg>
            {cartCount > 0 && <span className="dock-indicator" aria-hidden="true" />}
          </a>
          <a className="dock-btn" href="/Buyer/Orders" title="Đơn mua của tôi" aria-label="Đơn mua">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 4 7.5v9L12 21l8-4.5v-9zM4 7.5 12 12l8-4.5M12 12v9" /></svg>
          </a>
          <a
            className="dock-btn"
            href={cart || cartState.state === 'forbidden' ? '/Identity/Account/Manage' : loginUrl}
            title={cartState.state === 'guest' ? 'Đăng nhập' : 'Tài khoản'}
            aria-label={cartState.state === 'guest' ? 'Đăng nhập' : 'Tài khoản'}
          >
            <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="8" r="4" /><path d="M4.5 20a7.5 7.5 0 0 1 15 0" /></svg>
          </a>
        </aside>

        <div className="shop-shell spatial-glass-window">
          <header className="shop-header">
            <a
              className="brand"
              href={import.meta.env.BASE_URL}
              aria-label="Foliom · BookHaven, cửa hàng"
              onClick={event => {
                if (activeBook || view !== 'shop') {
                  event.preventDefault();
                  showShopHome();
                }
              }}
            >
              <span className="brand-mark" aria-hidden="true" />
              <span>Foliom <small>BOOKHAVEN</small></span>
            </a>

            <div className="header-search">
              <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="m20 20-3.8-3.8" /></svg>
              <input
                type="search"
                value={query}
                onChange={event => {
                  setQuery(event.target.value);
                  if (activeBook || view !== 'shop') showShopHome();
                }}
                placeholder="Tìm tên sách, tác giả, thể loại…"
                aria-label="Tìm kiếm sách trong danh mục"
              />
            </div>

            <nav aria-label="Điều hướng cửa hàng">
              <a href="#danh-muc" className={view === 'shop' ? 'nav-active' : ''} onClick={() => showShopHome()}>Danh mục</a>
              <button
                type="button"
                className={`nav-link-btn ${view === 'library' ? 'nav-active' : ''}`}
                onClick={showLibrary}
              >
                Tủ Ebook{libraryCount > 0 ? ` (${libraryCount})` : ''}
              </button>
              <a href="#gio-hang">Giỏ hàng{cartCount > 0 ? ` (${cartCount})` : ''}</a>
              <a href="/Buyer/Orders">Đơn mua</a>
              <a className="pill" href={cart || cartState.state === 'forbidden' ? '/Identity/Account/Manage' : loginUrl}>
                {cartState.state === 'guest' ? 'Đăng nhập' : 'Tài khoản'}
              </a>
            </nav>
          </header>

          {!isOnline && (
            <div className="offline-banner" role="status">
              <strong>Đang ở chế độ ngoại tuyến.</strong> Bạn vẫn có thể đọc các cuốn Ebook đã mã hóa &amp; lưu sẵn trong Tủ Ebook (không cần Internet).
            </div>
          )}

          <main id="noi-dung" tabIndex={-1}>
            {view === 'library' ? (
              /* EBOOK LIBRARY VIEW */
              <div className="shop-columns">
                <section className="panel spatial-card" aria-labelledby="library-title">
                  <div className="panel-head">
                    <div>
                      <p className="eyebrow">Tủ sách cá nhân · Bảo vệ AES-GCM</p>
                      <h1 id="library-title" className="library-heading">Tủ sách Ebook của bạn</h1>
                    </div>
                    {isOnline && (
                      <button type="button" className="pill glass compact" onClick={showShopHome}>
                        ← Khám phá thêm sách
                      </button>
                    )}
                  </div>

                  {displayOfflineOnly ? (
                    offlineBooks.length ? (
                      <ul className="book-grid" aria-label="Ebook đã lưu đọc ngoại tuyến">
                        {offlineBooks.map(item => {
                          const palette = accentFor(item.skuId);
                          const progress = getSavedProgressPercent(item.skuId);
                          return (
                            <li className="book-card spatial-card-dark" key={item.skuId}>
                              <div className="card-ambient-glow" aria-hidden="true" style={{ backgroundColor: palette.glow }} />
                              <div className="book-cover-stage is-clickable" onClick={() => void openReader(item.skuId)}>
                                <BookCover3D skuId={item.skuId} title={item.title} category={item.category} edition={item.edition} size="shelf" tilted />
                                <span className={`genre-tag ${item.isExpired ? 'tag-expired' : 'tag-offline'}`}>
                                  {formatLeaseRemaining(item.expiresAt)}
                                </span>
                              </div>
                              <div className="book-info">
                                <h3>{item.title}</h3>
                                <p className="book-author">{item.author}</p>
                                <p className="book-meta">{item.skuName} · #{item.orderCode}</p>
                                <div className="library-progress-wrap">
                                  <div className="library-progress-track">
                                    <div className="library-progress-fill" style={{ width: `${progress}%` }} />
                                  </div>
                                  <span>{progress}%</span>
                                </div>
                                <div className="book-footer-row">
                                  <button
                                    type="button"
                                    className="pill primary compact"
                                    disabled={readerLoading || item.isExpired}
                                    onClick={() => void openReader(item.skuId)}
                                  >
                                    {item.isExpired ? 'Hết hạn' : 'Đọc offline'}
                                  </button>
                                  <button
                                    type="button"
                                    className="pill glass compact"
                                    onClick={() => void handleRemoveOffline(item.skuId, item.title)}
                                  >
                                    Xóa
                                  </button>
                                </div>
                              </div>
                            </li>
                          );
                        })}
                      </ul>
                    ) : (
                      <div className="empty-state">
                        <p>Chưa có Ebook nào được lưu đọc ngoại tuyến trên thiết bị này. Hãy kết nối mạng, vào Tủ Ebook và bấm <strong>Lưu đọc offline</strong>.</p>
                      </div>
                    )
                  ) : libraryState.state === 'loading' ? (
                    <p role="status" className="muted-copy">Đang tải tủ sách Ebook…</p>
                  ) : libraryState.state === 'guest' ? (
                    <div className="empty-state">
                      <p>Đăng nhập tài khoản Người mua để xem các ấn bản Ebook bạn đã sở hữu.</p>
                      <a className="pill primary" href={loginUrl}>Đăng nhập ngay</a>
                    </div>
                  ) : libraryState.state === 'forbidden' ? (
                    <p className="empty-state">Tủ sách Ebook chỉ dành cho tài khoản người mua.</p>
                  ) : library?.length ? (
                    <ul className="book-grid" aria-label="Ebook đã sở hữu">
                      {library.map(item => {
                        const palette = accentFor(item.skuId);
                        const progress = getSavedProgressPercent(item.skuId);
                        const savedOffline = offlineMap.get(item.skuId);
                        const savingThis = savingOfflineSkuId === item.skuId;
                        return (
                          <li className="book-card spatial-card-dark" key={item.skuId}>
                            <div className="card-ambient-glow" aria-hidden="true" style={{ backgroundColor: palette.glow }} />
                            <div className="book-cover-stage is-clickable" onClick={() => void openReader(item.skuId)}>
                              <BookCover3D skuId={item.skuId} title={item.title} category={item.category} edition={item.edition} size="shelf" tilted />
                              <span className={`genre-tag ${savedOffline && !savedOffline.isExpired ? 'tag-offline' : ''}`}>
                                {savedOffline && !savedOffline.isExpired
                                  ? `✓ ${formatLeaseRemaining(savedOffline.expiresAt)}`
                                  : `Đã sở hữu · #${item.orderCode}`}
                              </span>
                            </div>
                            <div className="book-info">
                              <h3>{item.title}</h3>
                              {item.edition && <p className="book-author">{item.edition.author}</p>}
                              <p className="book-meta">{item.skuName}</p>
                              <div className="library-progress-wrap">
                                <div className="library-progress-track">
                                  <div className="library-progress-fill" style={{ width: `${progress}%` }} />
                                </div>
                                <span>{progress}%</span>
                              </div>
                              <div className="library-card-actions">
                                <button
                                  type="button"
                                  className="pill primary compact"
                                  disabled={readerLoading}
                                  onClick={() => void openReader(item.skuId)}
                                >
                                  {progress > 0 ? 'Đọc tiếp' : 'Đọc ngay'}
                                </button>
                                {isOfflineVaultSupported() && (
                                  savedOffline && !savedOffline.isExpired ? (
                                    <button
                                      type="button"
                                      className="pill glass compact"
                                      onClick={() => void handleRemoveOffline(item.skuId, item.title)}
                                    >
                                      Xóa offline
                                    </button>
                                  ) : (
                                    <button
                                      type="button"
                                      className="pill glass compact"
                                      disabled={savingThis}
                                      onClick={() => void handleSaveOffline(item)}
                                    >
                                      {savingThis ? 'Đang mã hóa…' : 'Lưu offline'}
                                    </button>
                                  )
                                )}
                              </div>
                            </div>
                          </li>
                        );
                      })}
                    </ul>
                  ) : (
                    <div className="empty-state">
                      <p>Bạn chưa sở hữu cuốn Ebook nào. Khi đặt mua Ebook và thanh toán VNPay thành công, sách sẽ tự động mở khóa tại đây và có thể lưu mã hóa để đọc không cần Internet.</p>
                      <button type="button" className="pill primary" onClick={showShopHome}>
                        Khám phá kho Ebook
                      </button>
                    </div>
                  )}
                </section>

                {cartPanel}
              </div>
            ) : activeBook ? (
              /* BOOK DETAIL VIEW */
              <div className="detail-layout">
                <div className="detail-main-column">
                  <div className="detail-breadcrumb">
                    <button type="button" className="pill glass compact" onClick={showShopHome}>
                      ← Quay lại danh mục
                    </button>
                    <span className="detail-crumb-sep" aria-hidden="true">/</span>
                    <button
                      type="button"
                      className="crumb-link"
                      onClick={() => {
                        setSelected(activeBook.category);
                        showShopHome();
                      }}
                    >
                      {activeBook.category}
                    </button>
                  </div>

                  <article className="detail-hero spatial-card-dark" key={activeBook.skuId}>
                    <div
                      className="detail-ambient-orb"
                      aria-hidden="true"
                      style={{ backgroundColor: accentFor(activeBook.skuId).glow }}
                    />
                    <div className="detail-cover-col">
                      <BookCover3D
                        skuId={activeBook.skuId}
                        title={activeBook.title}
                        category={activeBook.category}
                        edition={activeBook.edition}
                        available={activeBook.available}
                        size="detail"
                        tilted
                      />
                      <div className="stone-plinth detail-plinth" aria-hidden="true" />
                    </div>

                    <div className="detail-info-col">
                      <div className="hero-chips">
                        <span className="glass-chip">{activeBook.category}</span>
                        <span className="glass-chip">
                          {activeBook.format === 'Ebook' ? 'Sách điện tử (Ebook)' : 'Ấn bản giấy'}
                        </span>
                        <span className={`glass-chip ${activeBook.available ? 'chip-ok' : 'chip-oos'}`}>
                          {activeBook.available ? 'Còn hàng' : 'Hết hàng'}
                        </span>
                        {activeEbookSku && ownedEbookIds.has(activeEbookSku.skuId) && (
                          <span className="glass-chip chip-ok">Đã sở hữu Ebook</span>
                        )}
                      </div>

                      <h1 className="detail-title">{activeBook.title}</h1>
                      {activeBook.edition && (
                        <p className="detail-author">Tác giả: <strong>{activeBook.edition.author}</strong></p>
                      )}

                      <div className="detail-price-row">
                        <strong className="detail-price">{vnd.format(activeBook.priceVnd)}</strong>
                        <span className="detail-sku-tag">{activeBook.skuName}</span>
                      </div>

                      {activeVariants.length > 1 && (
                        <div className="variant-picker">
                          <p className="eyebrow">Chọn phiên bản / Định dạng</p>
                          <div className="variant-list" role="radiogroup" aria-label="Chọn phiên bản sách">
                            {activeVariants.map(variant => (
                              <button
                                key={variant.skuId}
                                type="button"
                                role="radio"
                                aria-checked={variant.skuId === activeBook.skuId}
                                className={`variant-btn ${variant.skuId === activeBook.skuId ? 'is-active' : ''}`}
                                onClick={() => {
                                  setDetailSkuId(variant.skuId);
                                  setDetailQty(1);
                                }}
                              >
                                <span className="variant-name">{variant.skuName}</span>
                                <span className="variant-sub">
                                  {variant.format === 'Ebook' ? 'Ebook' : 'Sách giấy'} · {vnd.format(variant.priceVnd)}
                                </span>
                              </button>
                            ))}
                          </div>
                        </div>
                      )}

                      <div className="detail-buy-bar">
                        {activeEbookSku && (
                          <button
                            type="button"
                            className={`pill ${ownedEbookIds.has(activeEbookSku.skuId) ? 'primary' : 'glass'}`}
                            disabled={readerLoading}
                            onClick={() => void openReader(activeEbookSku.skuId)}
                          >
                            {ownedEbookIds.has(activeEbookSku.skuId) ? 'Đọc Ebook ngay' : 'Đọc thử Ebook'}
                          </button>
                        )}

                        {activeBook.available && cart && activeBook.format !== 'Ebook' && (
                          <div className="qty-stepper" aria-label="Chọn số lượng">
                            <button
                              type="button"
                              aria-label="Giảm số lượng"
                              disabled={busy || detailQty <= 1}
                              onClick={() => setDetailQty(q => Math.max(1, q - 1))}
                            >
                              −
                            </button>
                            <span>{detailQty}</span>
                            <button
                              type="button"
                              aria-label="Tăng số lượng"
                              disabled={busy || detailQty >= cart.maxQuantity}
                              onClick={() => setDetailQty(q => Math.min(cart.maxQuantity, q + 1))}
                            >
                              +
                            </button>
                          </div>
                        )}

                        {!activeBook.available ? (
                          <span className="pill glass is-disabled">Tạm hết hàng</span>
                        ) : cart ? (
                          <button
                            type="button"
                            className="pill primary"
                            disabled={busy}
                            onClick={() =>
                              void changeCart(
                                'cart/items',
                                'POST',
                                `Đã thêm ${detailQty} × ${activeBook.title} (${activeBook.skuName}) vào giỏ.`,
                                { skuId: activeBook.skuId, quantity: activeBook.format === 'Ebook' ? 1 : detailQty }
                              )
                            }
                          >
                            Thêm vào giỏ · {vnd.format(activeBook.priceVnd * (activeBook.format === 'Ebook' ? 1 : detailQty))}
                          </button>
                        ) : cartState.state === 'guest' ? (
                          <a className="pill primary" href={loginUrl}>Đăng nhập để mua</a>
                        ) : null}

                        {cart?.canCheckout && !busy && (
                          <a className="pill glass" href="/Buyer/Checkout">Đi tới thanh toán</a>
                        )}
                      </div>

                      <div className="detail-description-box">
                        <h2>Giới thiệu ấn bản</h2>
                        <p>
                          {activeBook.edition?.description ??
                            `Ấn phẩm "${activeBook.title}" thuộc thể loại ${activeBook.category}, phát hành dưới dạng ${activeBook.skuName}.`}
                        </p>
                        <dl className="detail-meta-grid">
                          <div>
                            <dt>Thể loại</dt>
                            <dd>{activeBook.category}</dd>
                          </div>
                          <div>
                            <dt>Định dạng</dt>
                            <dd>{activeBook.skuName} ({activeBook.format === 'Ebook' ? 'Sách điện tử' : 'Sách giấy'})</dd>
                          </div>
                          <div>
                            <dt>Mã SKU</dt>
                            <dd>#{activeBook.skuId}</dd>
                          </div>
                          {activeBook.edition && (
                            <div>
                              <dt>Nhà phát hành</dt>
                              <dd>{activeBook.edition.publisher}</dd>
                            </div>
                          )}
                        </dl>
                        {activeBook.edition?.sourceUrl && (
                          <a className="detail-source-link" href={activeBook.edition.sourceUrl} target="_blank" rel="noreferrer">
                            Xem nguồn ấn bản xác minh ↗
                          </a>
                        )}
                      </div>
                    </div>
                  </article>

                  {relatedBooks.length > 0 && (
                    <section className="panel spatial-card" aria-labelledby="related-title">
                      <p className="eyebrow">Gợi ý đọc tiếp</p>
                      <h2 id="related-title">Có thể bạn cũng thích</h2>
                      <ul className="book-grid related-grid">
                        {relatedBooks.map(book => {
                          const palette = accentFor(book.skuId);
                          return (
                            <li
                              className="book-card spatial-card-dark is-clickable"
                              key={book.skuId}
                              onClick={() => openBookDetail(book.skuId)}
                            >
                              <div className="card-ambient-glow" aria-hidden="true" style={{ backgroundColor: palette.glow }} />
                              <div className="book-cover-stage">
                                <BookCover3D skuId={book.skuId} title={book.title} category={book.category} edition={book.edition} available={book.available} size="shelf" tilted />
                                <span className="genre-tag">{book.category}</span>
                              </div>
                              <div className="book-info">
                                <h3>
                                  <button type="button" className="card-title-btn" onClick={() => openBookDetail(book.skuId)}>
                                    {book.title}
                                  </button>
                                </h3>
                                {book.edition && <p className="book-author">{book.edition.author}</p>}
                                <strong className="amount">{vnd.format(book.priceVnd)}</strong>
                              </div>
                            </li>
                          );
                        })}
                      </ul>
                    </section>
                  )}
                </div>

                {cartPanel}
              </div>
            ) : (
              /* HOME / CATALOG VIEW */
              <>
                <section className="hero" aria-labelledby="shop-title">
                  <div className="hero-atmosphere" aria-hidden="true" />
                  <div className="hero-copy" key={heroBook?.skuId ?? 'hero-default'}>
                    <div className="hero-chips">
                      <span className="glass-chip">Editor&apos;s Pick</span>
                      {heroBook && (
                        <button
                          type="button"
                          className="glass-chip is-interactive"
                          onClick={() => setSelected(heroBook.category)}
                        >
                          {heroBook.category}
                        </button>
                      )}
                      {heroBook && (
                        <span className="glass-chip">
                          {heroBook.format === 'Ebook' ? 'Ebook' : 'Ấn bản giấy'}
                        </span>
                      )}
                    </div>

                    <h1 id="shop-title">{heroBook ? heroBook.title : 'Foliom'}</h1>
                    <p className="hero-tagline">
                      {heroBook?.edition?.author ?? 'Cuốn sách tiếp theo của bạn.'}
                    </p>
                    <p className="hero-desc">
                      {heroBook?.edition?.description ?? 'Khám phá những tựa sách tuyển chọn trong không gian kính mờ dành cho lần đọc tiếp theo.'}
                    </p>

                    <div className="hero-actions">
                      {heroBook && heroBook.format === 'Ebook' ? (
                        <button
                          type="button"
                          className="pill primary"
                          disabled={readerLoading}
                          onClick={() => void openReader(heroBook.skuId)}
                        >
                          {ownedEbookIds.has(heroBook.skuId) ? 'Đọc Ebook ngay' : 'Đọc thử ngay'}
                        </button>
                      ) : heroBook ? (
                        <button type="button" className="pill primary" onClick={() => openBookDetail(heroBook.skuId)}>
                          Xem chi tiết sách
                        </button>
                      ) : (
                        <a className="pill primary" href="#danh-muc">Khám phá danh mục</a>
                      )}
                      {heroBook && heroBook.available && cart ? (
                        <button
                          className="pill glass"
                          type="button"
                          disabled={busy}
                          onClick={() => void changeCart('cart/items', 'POST', `Đã thêm ${heroBook.title} vào giỏ.`, { skuId: heroBook.skuId, quantity: 1 })}
                        >
                          Thêm vào giỏ · <span className="amount-inline">{vnd.format(heroBook.priceVnd)}</span>
                        </button>
                      ) : heroBook && cartState.state === 'guest' ? (
                        <a className="pill glass" href={loginUrl}>
                          Đăng nhập · {vnd.format(heroBook.priceVnd)}
                        </a>
                      ) : null}
                    </div>
                  </div>

                  <div className="hero-pedestal-stage">
                    {heroBook ? (
                      <div
                        className="hero-spotlight-wrap is-clickable"
                        key={heroBook.skuId}
                        onClick={() => openBookDetail(heroBook.skuId)}
                        title={`Xem chi tiết ${heroBook.title}`}
                      >
                        <div
                          className="hero-ambient-orb"
                          aria-hidden="true"
                          style={{ backgroundColor: accentFor(heroBook.skuId).glow }}
                        />
                        <BookCover3D
                          skuId={heroBook.skuId}
                          title={heroBook.title}
                          category={heroBook.category}
                          edition={heroBook.edition}
                          available={heroBook.available}
                          size="hero"
                          tilted
                        />
                        <div className="stone-plinth" aria-hidden="true" />
                      </div>
                    ) : (
                      <div className="hero-placeholder" aria-hidden="true" />
                    )}

                    {featured.length > 1 && (
                      <div className="hero-controls" aria-label="Chuyển sách nổi bật">
                        <div className="hero-dots" aria-hidden="true">
                          {featured.map((item, idx) => (
                            <button
                              key={item.skuId}
                              type="button"
                              className={`hero-dot ${idx === heroIndex % featured.length ? 'is-active' : ''}`}
                              onClick={() => setHeroIndex(idx)}
                              tabIndex={-1}
                            />
                          ))}
                        </div>
                        <button
                          type="button"
                          className="circle-glass-btn"
                          aria-label="Sách nổi bật trước"
                          onClick={() => setHeroIndex(prev => (prev - 1 + featured.length) % featured.length)}
                        >
                          ‹
                        </button>
                        <button
                          type="button"
                          className="circle-glass-btn"
                          aria-label="Sách nổi bật tiếp theo"
                          onClick={() => setHeroIndex(prev => (prev + 1) % featured.length)}
                        >
                          ›
                        </button>
                      </div>
                    )}
                  </div>
                </section>

                <div className="shop-columns">
                  <section id="danh-muc" className="panel spatial-card" aria-labelledby="catalog-title">
                    <div className="panel-head">
                      <div>
                        <p className="eyebrow">Khám phá</p>
                        <h2 id="catalog-title">Danh mục sách</h2>
                      </div>
                      {categories.length > 0 && (
                        <div className="category-filter">
                          <label htmlFor="category" className="sr-only">Thể loại</label>
                          <select id="category" value={category} onChange={event => setSelected(event.target.value)}>
                            <option value="">Tất cả thể loại</option>
                            {categories.map(name => <option key={name}>{name}</option>)}
                          </select>
                        </div>
                      )}
                    </div>

                    {categories.length > 0 && (
                      <div className="category-pills" role="group" aria-label="Lọc nhanh theo thể loại">
                        <button
                          type="button"
                          className={`cat-pill ${category === '' ? 'is-active' : ''}`}
                          onClick={() => setSelected('')}
                        >
                          Tất cả
                        </button>
                        {categories.map(name => (
                          <button
                            key={name}
                            type="button"
                            className={`cat-pill ${category === name ? 'is-active' : ''}`}
                            onClick={() => setSelected(name)}
                          >
                            {name}
                          </button>
                        ))}
                      </div>
                    )}

                    {catalog.state === 'loading' ? <p role="status" className="muted-copy">Đang tải danh mục…</p> : catalog.state === 'error' ? (
                      <div className="empty-state">
                        <p>{catalog.message}</p>
                        {offlineBooks.length > 0 ? (
                          <button type="button" className="pill primary" onClick={showLibrary}>
                            Mở Tủ Ebook ngoại tuyến ({offlineBooks.length})
                          </button>
                        ) : (
                          <a href="/Buyer/Catalog">Mở danh mục BookHaven</a>
                        )}
                      </div>
                    ) : visibleBooks?.length ? (
                      <ul className="book-grid" aria-label="Danh sách sách">
                        {visibleBooks.map(book => {
                          const palette = accentFor(book.skuId);
                          const isOwned = ownedEbookIds.has(book.skuId);
                          return (
                            <li
                              className="book-card spatial-card-dark is-clickable"
                              key={book.skuId}
                              onClick={() => openBookDetail(book.skuId)}
                            >
                              <div
                                className="card-ambient-glow"
                                aria-hidden="true"
                                style={{ backgroundColor: palette.glow }}
                              />
                              <div className="book-cover-stage">
                                <BookCover3D
                                  skuId={book.skuId}
                                  title={book.title}
                                  category={book.category}
                                  edition={book.edition}
                                  available={book.available}
                                  size="shelf"
                                  tilted
                                />
                                <span className={`genre-tag ${isOwned ? 'tag-offline' : ''}`}>
                                  {isOwned ? 'Đã sở hữu · Ebook' : book.category}
                                </span>
                              </div>
                              <div className="book-info">
                                <h3>
                                  <button
                                    type="button"
                                    className="card-title-btn"
                                    onClick={event => {
                                      event.stopPropagation();
                                      openBookDetail(book.skuId);
                                    }}
                                  >
                                    {book.title}
                                  </button>
                                </h3>
                                {book.edition && <p className="book-author">{book.edition.author}</p>}
                                <p className="book-meta">{book.skuName} · {book.format === 'Ebook' ? 'Sách điện tử' : 'Sách giấy'}</p>
                                <div className="book-footer-row" onClick={event => event.stopPropagation()}>
                                  <strong className="amount">{vnd.format(book.priceVnd)}</strong>
                                  {isOwned ? (
                                    <button
                                      className="pill primary compact"
                                      type="button"
                                      disabled={readerLoading}
                                      onClick={() => void openReader(book.skuId)}
                                    >
                                      Đọc ngay
                                    </button>
                                  ) : !book.available ? (
                                    <span className="oos-label">Hết hàng</span>
                                  ) : cart ? (
                                    <button
                                      className="pill primary compact"
                                      type="button"
                                      disabled={busy}
                                      aria-label={`Thêm ${book.title} (${book.skuName}) vào giỏ`}
                                      onClick={() => void changeCart('cart/items', 'POST', `Đã thêm ${book.title} vào giỏ.`, { skuId: book.skuId, quantity: 1 })}
                                    >
                                      + Giỏ
                                    </button>
                                  ) : cartState.state === 'guest' ? (
                                    <a className="login-buy-link" href={loginUrl}>Đăng nhập</a>
                                  ) : null}
                                </div>
                              </div>
                            </li>
                          );
                        })}
                      </ul>
                    ) : (
                      <div className="empty-state">
                        <p>Chưa có sách phù hợp để hiển thị.</p>
                        {query || category ? (
                          <button type="button" className="pill" onClick={() => { setQuery(''); setSelected(''); }}>
                            Xóa bộ lọc
                          </button>
                        ) : (
                          <a href="/Buyer/Catalog">Mở danh mục BookHaven</a>
                        )}
                      </div>
                    )}
                  </section>

                  {cartPanel}
                </div>
              </>
            )}
          </main>

          <footer className="shop-footer">
            <span>Foliom · BookHaven Spatial Edition</span>
            <nav aria-label="Khu vực quản lý">
              <a href="/Seller/Home">Kênh người bán</a>
              <a href="/Admin/Home">Quản trị</a>
            </nav>
          </footer>
        </div>
      </div>

      {readerState && (
        <EbookReaderModal
          data={readerState.data}
          readingOffline={readerState.offline}
          canBuy={Boolean(cart) && isOnline}
          isGuest={cartState.state === 'guest'}
          loginUrl={loginUrl}
          onClose={() => setReaderState(null)}
          onBuyEbook={() => {
            const target = readerState.data;
            setReaderState(null);
            void changeCart('cart/items', 'POST', `Đã thêm Ebook "${target.title}" vào giỏ.`, {
              skuId: target.skuId,
              quantity: 1,
            });
          }}
        />
      )}

      {feedback && (
        <p className={`cart-feedback ${feedback.error ? 'is-error' : ''}`} role={feedback.error ? 'alert' : 'status'}>
          <span className="feedback-dot" aria-hidden="true" />
          <span>{feedback.message}</span>
        </p>
      )}
    </div>
  );
}
