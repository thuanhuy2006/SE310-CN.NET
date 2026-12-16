// Node 22.13+. Pass the isolated build's BookHaven.Web.dll; never targets a running server.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { randomBytes } from 'node:crypto';
import { DatabaseSync } from 'node:sqlite';
import { setTimeout as delay } from 'node:timers/promises';

const [dotnet, dll, contentRoot = 'src/BookHaven.Web'] = process.argv.slice(2);
assert.ok(dotnet && dll, 'Usage: node tests/Shop.Api.Checks.mjs <dotnet> <BookHaven.Web.dll> [content-root]');
const scratch = await mkdtemp(join(tmpdir(), 'bookhaven-shop-'));
const dbPath = join(scratch, 'shop.db');
const password = `Qa9!${randomBytes(16).toString('hex')}`;
function launch() {
  const child = spawn(dotnet, [resolve(dll), '--urls', 'http://127.0.0.1:0'], {
    cwd: resolve(contentRoot),
    env: { ...process.env, APPDATA: scratch, HOME: scratch, USERPROFILE: scratch,
      ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
      Database__Provider: 'Sqlite', ConnectionStrings__DefaultConnection: `Data Source=${dbPath}`,
      BootstrapAdmin__Email: 'admin-shop-check@bookhaven.local', BootstrapAdmin__Password: password,
      Logging__LogLevel__Default: 'Warning', 'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information' },
    stdio: ['ignore', 'pipe', 'ignore'],
  });
  const exited = once(child, 'exit');
  let stdout = '';
  child.stdout.on('data', chunk => { stdout += chunk; });
  return {
    async stop() { if (child.exitCode === null) child.kill(); await exited; },
    async origin() {
      let origin;
      for (let i = 0; i < 150 && child.exitCode === null; i++) {
        origin = stdout.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
        if (origin) break;
        await delay(200);
      }
      assert.ok(origin, 'Temporary backend did not start');
      return origin;
    },
  };
}
let server = launch();
try {
  let origin = await server.origin();
  const session = () => {
    const cookies = new Map();
    return async (path, status, options = {}) => {
      const response = await fetch(origin + path, { ...options, redirect: 'manual', headers: {
        Cookie: [...cookies.values()].join('; '), ...options.headers,
      } });
      for (const header of response.headers.getSetCookie()) {
        const pair = header.split(';', 1)[0];
        cookies.set(pair.split('=', 1)[0], pair);
      }
      assert.equal(response.status, status, `${options.method ?? 'GET'} ${path}`);
      if (path.startsWith('/api/shop/')) assert.match(response.headers.get('cache-control') ?? '', /no-store/);
      return { response, body: await response.text() };
    };
  };
  function formToken(html) {
    const token = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
    assert.ok(token, 'Razor form request token');
    return token;
  }
  function decode(html) {
    return html.replace(/&#(x[\da-f]+|\d+);/gi, (_, code) => String.fromCodePoint(Number(code.replace(/^x/i, '0x'))));
  }
  async function login(email) {
    const send = session();
    const path = '/Identity/Account/Login?returnUrl=%2Fshop%2F';
    const { body } = await send(path, 200);
    const { response } = await send(path, 302, { method: 'POST', body: new URLSearchParams({
      'Input.Email': email, 'Input.Password': password, __RequestVerificationToken: formToken(body),
    }) });
    assert.equal(response.headers.get('location'), '/shop/');
    return send;
  }
  const api = '/api/shop';
  const readJson = result => JSON.parse(result.body);
  const guest = session();
  assert.match((await guest('/', 200)).body, /href="\/shop\/"/);
  const privacy = await guest('/Home/Privacy', 301);
  const policy = privacy.response.headers.get('location');
  assert.match(policy, /^\/Home\/Policy(?:\?|\/)\S*bao-mat/i);
  await guest(policy, 200);
  await guest('/Buyer/Catalog', 200);
  const shop = (await guest('/shop/', 200)).body;
  for (const [attribute, ext, mime] of [['src', 'js', /javascript/], ['href', 'css', /text\/css/]]) {
    const asset = shop.match(new RegExp(`${attribute}="(/shop/assets/[^"/]+\\.${ext})"`))?.[1];
    assert.ok(asset, `Missing built /shop/ ${ext}; run npm run build first`);
    const { response, body } = await guest(asset, 200);
    assert.match(response.headers.get('content-type') ?? '', mime);
    if (ext === 'css') {
      const media = [...new Set([...body.matchAll(/\/shop\/assets\/[\w.-]+\.woff2/g)].map(match => match[0]))];
      assert.ok(media.length > 0, 'Shop font assets');
      for (const path of media) await guest(path, 200);
    }
  }
  const catalog = readJson(await guest(`${api}/catalog`, 200));
  const book = catalog.find(sku => sku.title === 'Dế mèn phiêu lưu ký' && sku.format === 'Physical' && sku.available);
  const hidden = catalog.find(sku => sku.title !== book?.title && !sku.edition);
  assert.ok(book && hidden && book.category);
  assert.equal(book.priceVnd, 65000);
  const db = new DatabaseSync(dbPath);
  try {
    assert.equal(db.prepare('UPDATE Products SET IsPublished = 0 WHERE Id = (SELECT ProductId FROM Skus WHERE Id = ?)').run(hidden.skuId).changes, 1);
  } finally { db.close(); }
  assert.ok(readJson(await guest(`${api}/catalog`, 200)).every(sku => sku.title !== hidden.title));
  assert.equal(readJson(await guest(`${api}/cart`, 401)).status, 401);
  const itemPath = `${api}/cart/items`;
  const add = { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ skuId: book.skuId, quantity: 1 }) };
  assert.equal(readJson(await guest(itemPath, 401, add)).status, 401);
  const admin = await login('admin-shop-check@bookhaven.local');
  assert.equal(readJson(await admin(`${api}/cart`, 403)).status, 403);
  assert.equal(readJson(await admin(itemPath, 403, add)).status, 403);

  const buyer = await login('buyer@bookhaven.local');
  const empty = readJson(await buyer(`${api}/cart`, 200));
  assert.deepEqual(empty.items, []);
  assert.ok(empty.csrfHeader && empty.csrfToken);
  await buyer(itemPath, 400, add);
  assert.deepEqual(readJson(await buyer(`${api}/cart`, 200)).items, []);
  const change = (path, method, status, data) => buyer(path, status, { method, headers: {
    'Content-Type': 'application/json', [empty.csrfHeader]: empty.csrfToken,
  }, body: data === undefined ? undefined : JSON.stringify(data) });
  await change(itemPath, 'POST', 400, { skuId: hidden.skuId, quantity: 1 });
  await change(itemPath, 'POST', 400, { skuId: book.skuId, quantity: 0 });
  const added = readJson(await change(itemPath, 'POST', 200, { skuId: book.skuId, quantity: 1 }));
  const [line] = added.items;
  assert.equal(line.title, book.title);
  assert.equal(line.lineTotalVnd, book.priceVnd);
  assert.equal(added.canCheckout, true);
  const razor = await buyer('/Buyer/Cart', 200);
  assert.match(razor.body, new RegExp(`id="q-${line.id}"[^>]*value="1"`));
  assert.deepEqual(readJson(await buyer(`${api}/cart`, 200)).items, added.items);
  await buyer(`${itemPath}/${line.id}`, 400, { method: 'DELETE' });
  await change(`${itemPath}/0`, 'PATCH', 400, { quantity: 2 });
  await change(`${api}/cart/selection`, 'PUT', 400, { itemIds: [line.id, 2147483647] });
  const updated = readJson(await change(`${itemPath}/${line.id}`, 'PATCH', 200, { quantity: 2 }));
  assert.equal(updated.items[0].quantity, 2);
  const deselected = readJson(await change(`${api}/cart/selection`, 'PUT', 200, { itemIds: [] }));
  assert.equal(deselected.items[0].isSelected, false);
  assert.equal(deselected.totalVnd, 0);
  assert.equal(deselected.canCheckout, false);
  assert.equal(readJson(await change(`${api}/cart/selection`, 'PUT', 200, { itemIds: [line.id] })).canCheckout, true);
  assert.deepEqual(readJson(await change(`${itemPath}/${line.id}`, 'DELETE', 200)).items, []);
  console.log('PASS: /shop/ assets, Razor/Identity, catalog visibility, guest/admin denial, CSRF, validation, shared cart mutations');

  await change(itemPath, 'POST', 200, { skuId: book.skuId, quantity: 1 });
  const checkout = await buyer('/Buyer/Checkout', 200);
  assert.ok(decode(checkout.body).includes(book.title));
  const { response: placed } = await buyer('/Buyer/Checkout', 302, { method: 'POST', body: new URLSearchParams({
    __RequestVerificationToken: formToken(checkout.body),
    'Form.RecipientName': 'Shop QA', 'Form.Phone': '0900000000', 'Form.Address': '123 Duong Kiem Thu, TP HCM',
    'Form.PaymentMethod': 'Cod',
  }) });
  const ordersPath = placed.headers.get('location');
  assert.match(ordersPath, /^\/Buyer\/Orders(?:\/Index)?\?group=\d+$/);
  const orders = await buyer(ordersPath, 200);
  const detailPath = orders.body.match(/href="(\/Buyer\/Orders\/Details\/\d+)"/)?.[1];
  assert.ok(detailPath, 'Order details link');
  for (let load = 0; load < 2; load++) {
    const detail = decode((await buyer(detailPath, 200)).body);
    assert.ok(detail.includes(book.title));
    assert.match(detail, /Thanh toán khi nhận hàng \(COD\)/);
    assert.match(detail, /Chờ xác nhận/);
  }
  assert.deepEqual(readJson(await buyer(`${api}/cart`, 200)).items, []);
  console.log(`PASS: ${book.title}, Razor COD, persisted order detail after reload, cart cleared`);

  const editions = catalog.filter(sku => sku.edition);
  assert.equal(new Set(editions.map(sku => sku.edition.coverUrl)).size, 6);
  assert.equal(editions.length, 6);
  assert.equal(book.edition, null);
  assert.ok(catalog.filter(sku => sku.title.startsWith('Truyện Kiều')).every(sku => sku.edition === null));
  for (const { edition, format } of editions) {
    assert.equal(format, 'Ebook');
    assert.equal(edition.publisher, 'Standard Ebooks');
    assert.ok(edition.author && edition.description);
    assert.match(edition.sourceUrl, /^https:\/\/standardebooks\.org\/ebooks\//);
    assert.match(edition.coverUrl, /^\/covers\/[a-z-]+\.webp$/);
    const image = await fetch(origin + edition.coverUrl);
    assert.equal(image.status, 200);
    assert.match(image.headers.get('content-type'), /image\/webp/);
    assert.equal(Buffer.from(await image.arrayBuffer()).toString('ascii', 8, 12), 'WEBP');
  }
  await change(itemPath, 'POST', 200, { skuId: book.skuId, quantity: 1 });
  await server.stop();
  const withDb = action => { const db = new DatabaseSync(dbPath); try { return action(db); } finally { db.close(); } };
  const legacySnapshot = withDb(db => {
    // Simulate the existing demo: remove only new edition fixtures; keep the real checkout and cart rows.
    for (const { skuId } of editions) {
      const { ProductId } = db.prepare('SELECT ProductId FROM Skus WHERE Id = ?').get(skuId);
      db.prepare('DELETE FROM Skus WHERE Id = ?').run(skuId);
      db.prepare('DELETE FROM Products WHERE Id = ?').run(ProductId);
    }
    db.prepare('UPDATE Skus SET Price = ?, Stock = ? WHERE Id = ?').run(65432, 7, book.skuId);
    const original = 'Pride and Prejudice';
    const seller = db.prepare('SELECT SellerId, CategoryId FROM Products WHERE Id = (SELECT ProductId FROM Skus WHERE Id = ?)').get(book.skuId);
    const { lastInsertRowid } = db.prepare(`
      INSERT INTO Products (Title, NormalizedTitle, CategoryId, SellerId, IsPublished, IsFeatured, FeaturedSortOrder, CreatedAt)
      VALUES (?, ?, ?, ?, 1, 0, 0, CURRENT_TIMESTAMP)
    `).run(original, original.toLowerCase(), seller.CategoryId, seller.SellerId);
    db.prepare('INSERT INTO Skus (ProductId, Name, Format, Price) VALUES (?, ?, ?, ?)').run(lastInsertRowid, 'EPUB · Standard Ebooks', 'Ebook', 1);
    return {
      baseline: ['Products', 'Skus', 'OrderGroups', 'Orders', 'OrderItems', 'CartItems'].map(table => db.prepare(`SELECT * FROM ${table} ORDER BY Id`).all()),
      userIds: db.prepare('SELECT Id FROM AspNetUsers ORDER BY Id').all(),
    };
  });
  for (let restart = 0; restart < 2; restart++) {
    server = launch();
    origin = await server.origin();
    const rows = readJson(await guest(`${api}/catalog`, 200));
    assert.equal(rows.filter(sku => sku.edition).length, 6);
    assert.equal(rows.find(sku => sku.skuId === book.skuId).priceVnd, 65432);
    assert.equal(rows.filter(sku => sku.title === 'Pride and Prejudice' && sku.edition === null).length, 1);
    withDb(db => {
      ['Products', 'Skus', 'OrderGroups', 'Orders', 'OrderItems', 'CartItems'].forEach((table, i) => {
        const original = legacySnapshot.baseline[i];
        assert.deepEqual(db.prepare(`SELECT * FROM ${table} ORDER BY Id`).all().slice(0, original.length), original);
      });
      assert.deepEqual(db.prepare('SELECT Id FROM AspNetUsers ORDER BY Id').all(), legacySnapshot.userIds);
      assert.equal(db.prepare('SELECT COUNT(*) AS Count FROM Products').get().Count, legacySnapshot.baseline[0].length + 6);
    });
    await server.stop();
  }
  console.log('PASS: six verified WebP covers, backfill/restart idempotence, seller isolation and existing rows preserved');
} finally {
  await server.stop();
  await rm(scratch, { recursive: true, force: true, maxRetries: 4 });
}
