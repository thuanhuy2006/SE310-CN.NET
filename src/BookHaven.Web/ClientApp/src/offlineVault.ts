import type { EbookReaderData } from './EbookReaderModal';

const DB_NAME = 'foliom-offline-vault';
const DB_VERSION = 1;
const KEY_STORE = 'keys';
const BOOK_STORE = 'books';
const DEVICE_KEY_ID = 'aes-gcm-device-key';
const DEFAULT_LEASE_MS = 14 * 24 * 60 * 60 * 1000;

export type OfflineEditionMeta = {
  author: string;
  publisher: string;
  description: string;
  coverUrl: string;
  sourceUrl: string;
};

export type OfflineBookSummary = {
  skuId: number;
  title: string;
  author: string;
  category: string;
  skuName: string;
  orderCode: string;
  edition: OfflineEditionMeta | null;
  savedAt: number;
  expiresAt: number;
  isExpired: boolean;
};

type StoredOfflineRecord = {
  skuId: number;
  title: string;
  author: string;
  category: string;
  skuName: string;
  orderCode: string;
  edition: OfflineEditionMeta | null;
  savedAt: number;
  expiresAt: number;
  iv: Uint8Array;
  ciphertext: ArrayBuffer;
};

export function isOfflineVaultSupported(): boolean {
  return typeof window !== 'undefined' && 'indexedDB' in window && Boolean(window.crypto?.subtle);
}

function openVaultDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const req = window.indexedDB.open(DB_NAME, DB_VERSION);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(KEY_STORE)) db.createObjectStore(KEY_STORE);
      if (!db.objectStoreNames.contains(BOOK_STORE)) db.createObjectStore(BOOK_STORE, { keyPath: 'skuId' });
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error('Không mở được kho lưu trữ ngoại tuyến.'));
  });
}

function txDone(tx: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error ?? new Error('Lỗi giao dịch IndexedDB.'));
    tx.onabort = () => reject(tx.error ?? new Error('Giao dịch IndexedDB bị hủy.'));
  });
}

function reqResult<T>(req: IDBRequest<T>): Promise<T> {
  return new Promise((resolve, reject) => {
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error('Lỗi đọc dữ liệu IndexedDB.'));
  });
}

async function getOrCreateDeviceKey(db: IDBDatabase): Promise<CryptoKey> {
  const readTx = db.transaction(KEY_STORE, 'readonly');
  const existing = await reqResult<CryptoKey | undefined>(readTx.objectStore(KEY_STORE).get(DEVICE_KEY_ID));
  if (existing) return existing;

  // Non-extractable AES-GCM 256-bit key: JS cannot export raw key bytes
  const key = await window.crypto.subtle.generateKey(
    { name: 'AES-GCM', length: 256 },
    false,
    ['encrypt', 'decrypt']
  );

  const writeTx = db.transaction(KEY_STORE, 'readwrite');
  writeTx.objectStore(KEY_STORE).put(key, DEVICE_KEY_ID);
  await txDone(writeTx);
  return key;
}

export async function saveBookOffline(
  data: EbookReaderData,
  orderCode: string,
  edition: OfflineEditionMeta | null
): Promise<OfflineBookSummary> {
  if (!isOfflineVaultSupported()) {
    throw new Error('Trình duyệt hiện tại không hỗ trợ mã hóa ngoại tuyến (Web Crypto + IndexedDB).');
  }
  if (!data.hasFullAccess) {
    throw new Error('Chỉ có thể lưu ngoại tuyến các Ebook bạn đã sở hữu.');
  }

  const db = await openVaultDb();
  try {
    const key = await getOrCreateDeviceKey(db);
    const iv = window.crypto.getRandomValues(new Uint8Array(12));
    const encoded = new TextEncoder().encode(JSON.stringify(data));
    const ciphertext = await window.crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, encoded);

    const now = Date.now();
    const serverExpiry = data.offlineLeaseExpiresAt ? Date.parse(data.offlineLeaseExpiresAt) : NaN;
    const expiresAt = Number.isFinite(serverExpiry) && serverExpiry > now ? serverExpiry : now + DEFAULT_LEASE_MS;

    const record: StoredOfflineRecord = {
      skuId: data.skuId,
      title: data.title,
      author: data.author,
      category: data.category,
      skuName: data.skuName,
      orderCode,
      edition,
      savedAt: now,
      expiresAt,
      iv,
      ciphertext,
    };

    const tx = db.transaction(BOOK_STORE, 'readwrite');
    tx.objectStore(BOOK_STORE).put(record);
    await txDone(tx);

    return {
      skuId: record.skuId,
      title: record.title,
      author: record.author,
      category: record.category,
      skuName: record.skuName,
      orderCode: record.orderCode,
      edition: record.edition,
      savedAt: record.savedAt,
      expiresAt: record.expiresAt,
      isExpired: false,
    };
  } finally {
    db.close();
  }
}

export async function listOfflineBooks(): Promise<OfflineBookSummary[]> {
  if (!isOfflineVaultSupported()) return [];
  const db = await openVaultDb();
  try {
    const tx = db.transaction(BOOK_STORE, 'readonly');
    const records = await reqResult<StoredOfflineRecord[]>(tx.objectStore(BOOK_STORE).getAll());
    const now = Date.now();
    return records
      .sort((a, b) => b.savedAt - a.savedAt)
      .map(record => ({
        skuId: record.skuId,
        title: record.title,
        author: record.author,
        category: record.category,
        skuName: record.skuName,
        orderCode: record.orderCode,
        edition: record.edition,
        savedAt: record.savedAt,
        expiresAt: record.expiresAt,
        isExpired: record.expiresAt <= now,
      }));
  } catch {
    return [];
  } finally {
    db.close();
  }
}

export async function readOfflineBook(
  skuId: number
): Promise<{ status: 'ok'; data: EbookReaderData; expiresAt: number } | { status: 'missing' } | { status: 'expired' }> {
  if (!isOfflineVaultSupported()) return { status: 'missing' };
  const db = await openVaultDb();
  try {
    const readTx = db.transaction([BOOK_STORE, KEY_STORE], 'readonly');
    const record = await reqResult<StoredOfflineRecord | undefined>(readTx.objectStore(BOOK_STORE).get(skuId));
    if (!record) return { status: 'missing' };
    if (record.expiresAt <= Date.now()) return { status: 'expired' };

    const key = await reqResult<CryptoKey | undefined>(readTx.objectStore(KEY_STORE).get(DEVICE_KEY_ID));
    if (!key) return { status: 'missing' };

    const plainBuffer = await window.crypto.subtle.decrypt(
      { name: 'AES-GCM', iv: new Uint8Array(record.iv) },
      key,
      record.ciphertext
    );
    const json = new TextDecoder().decode(plainBuffer);
    return { status: 'ok', data: JSON.parse(json) as EbookReaderData, expiresAt: record.expiresAt };
  } finally {
    db.close();
  }
}

export async function removeOfflineBook(skuId: number): Promise<void> {
  if (!isOfflineVaultSupported()) return;
  const db = await openVaultDb();
  try {
    const tx = db.transaction(BOOK_STORE, 'readwrite');
    tx.objectStore(BOOK_STORE).delete(skuId);
    await txDone(tx);
  } finally {
    db.close();
  }
}

export async function reconcileOfflineBooks(ownedSkuIds: Set<number>): Promise<OfflineBookSummary[]> {
  if (!isOfflineVaultSupported()) return [];
  const list = await listOfflineBooks();
  const revoked = list.filter(item => !ownedSkuIds.has(item.skuId));
  for (const item of revoked) {
    await removeOfflineBook(item.skuId);
  }
  return revoked.length ? listOfflineBooks() : list;
}

export async function clearOfflineVault(): Promise<void> {
  if (!isOfflineVaultSupported()) return;
  await new Promise<void>(resolve => {
    const req = window.indexedDB.deleteDatabase(DB_NAME);
    req.onsuccess = () => resolve();
    req.onerror = () => resolve();
    req.onblocked = () => resolve();
  });
}

export function formatLeaseRemaining(expiresAt: number): string {
  const diffMs = expiresAt - Date.now();
  if (diffMs <= 0) return 'Đã hết hạn offline';
  const days = Math.ceil(diffMs / (24 * 60 * 60 * 1000));
  return `Còn ${days} ngày offline`;
}
