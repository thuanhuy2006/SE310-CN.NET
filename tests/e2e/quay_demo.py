"""Quay clip demo: thao tác thật trên app, có con trỏ, phụ đề và thẻ tiêu đề, xuất MP4. Cách chạy: xem README.md cùng thư mục."""
import base64
import os
import subprocess
import sys
import time

import imageio_ffmpeg
from playwright.sync_api import sync_playwright

from harness import BASE, MAILS, SHOTS, SQL_CONNECTION, WORK, App, make_image, start_mailbox
from tron_luong import ADMIN, OTHER, SELLER_2, book_url, login, orders

OVERLAY = """
(() => {
  const draw = () => {
    if (window.top !== window || !document.body || document.getElementById('demo-bar')) return;
    const add = (id, css) => { const e = document.createElement('div'); e.id = id; e.style.cssText = css; document.documentElement.appendChild(e); return e; };
    const bar = add('demo-bar', 'position:fixed;left:0;right:0;bottom:26px;margin:auto;width:fit-content;max-width:1150px;z-index:2147483646;pointer-events:none;background:rgba(12,10,8,.92);color:#fff;font:500 23px/1.4 "Segoe UI",sans-serif;padding:12px 26px;border-radius:14px;border:1px solid #f4d4a1;text-align:center');
    const role = add('demo-role', 'position:fixed;left:20px;bottom:26px;z-index:2147483646;pointer-events:none;background:#f4d4a1;color:#2a1d10;font:700 17px "Segoe UI",sans-serif;padding:9px 16px;border-radius:999px');
    const dot = add('demo-dot', 'position:fixed;z-index:2147483647;pointer-events:none;width:26px;height:26px;margin:-13px 0 0 -13px;border-radius:50%;background:rgba(255,196,84,.55);border:2px solid #fff;box-shadow:0 0 10px rgba(0,0,0,.6);transition:transform .12s');
    const show = () => {
      bar.textContent = sessionStorage.demoText || ''; bar.style.display = bar.textContent ? '' : 'none';
      role.textContent = sessionStorage.demoRole || ''; role.style.display = role.textContent ? '' : 'none';
      dot.style.left = (sessionStorage.demoX || 760) + 'px'; dot.style.top = (sessionStorage.demoY || 420) + 'px';
    };
    window.demoShow = show; show();
    addEventListener('mousemove', e => { sessionStorage.demoX = e.clientX; sessionStorage.demoY = e.clientY; show(); }, true);
    addEventListener('mousedown', () => dot.style.transform = 'scale(.6)', true);
    addEventListener('mouseup', () => dot.style.transform = '', true);
  };
  document.readyState === 'loading' ? addEventListener('DOMContentLoaded', draw) : draw();
})();
"""
CARD = """<!doctype html><meta charset=utf-8><body style="margin:0;height:100vh;display:grid;place-content:center;text-align:center;color:#faf5e9;font-family:'Segoe UI',sans-serif;
background:radial-gradient(circle at 30%% 20%%,#7a6a52,#2b241c 60%%)"><div style="font-size:26px;letter-spacing:.12em;color:#f4d4a1">%s</div>
<h1 style="font:700 62px Georgia,serif;margin:18px 80px">%s</h1><div style="font-size:27px;line-height:1.6;max-width:1150px;margin:auto">%s</div></body>"""


class Film:
    """Ghi khung hình của trang đang thao tác. Đổi vai thì chuyển sang trang của vai đó."""

    def __init__(self):
        self.frames, self.cdp, self.cut, self.page = [], None, 0.0, None
        self.folder = WORK / "khung-hinh"
        self.folder.mkdir()

    def on(self, page, role=""):
        self.off()
        self.page = page
        page.bring_to_front()
        self.role = role
        if role:   # phụ đề của lần trước không còn đúng
            page.evaluate("r => { sessionStorage.demoText = ''; sessionStorage.demoRole = r; window.demoShow && demoShow(); }", role)
        self.cdp = page.context.new_cdp_session(page)
        self.cdp.on("Page.screencastFrame", self.save)
        self.cdp.send("Page.startScreencast", {"format": "jpeg", "quality": 92, "maxWidth": 1920, "maxHeight": 1080})

    def save(self, event):
        path = self.folder / f"{len(self.frames):06}.jpg"
        path.write_bytes(base64.b64decode(event["data"]))
        self.frames.append((path, event["metadata"]["timestamp"] - self.cut))
        self.cdp.send("Page.screencastFrameAck", {"sessionId": event["sessionId"]})

    def off(self):
        if self.cdp:
            self.cdp.detach()
            self.cdp = None

    def skip(self, work):
        """Làm việc ngoài hình (khởi động lại app, nạp dữ liệu) mà không để lại đoạn đứng hình."""
        self.off()
        started = time.time()
        result = work()
        self.cut += time.time() - started
        return result

    def say(self, text, seconds=None):
        self.page.evaluate("([t, r]) => { sessionStorage.demoText = t; sessionStorage.demoRole = r; window.demoShow && demoShow(); }", [text, self.role])
        self.page.wait_for_timeout(1000 * (seconds or max(2.6, len(text) / 17)))

    def click(self, target):
        target.scroll_into_view_if_needed()
        self.page.evaluate("y => scrollBy({top: y, behavior: 'smooth'})", target.bounding_box()["y"] - 380)
        self.page.wait_for_timeout(700)
        box = target.bounding_box()
        self.page.mouse.move(box["x"] + min(box["width"] / 2, 120), box["y"] + box["height"] / 2, steps=28)
        self.page.wait_for_timeout(250)
        target.click(position={"x": min(box["width"] / 2, 120), "y": box["height"] / 2})
        self.page.wait_for_load_state()
        self.page.wait_for_timeout(700)

    def type(self, target, text):
        self.click(target)
        target.fill("")
        target.press_sequentially(text, delay=45)

    def look(self, distance, seconds=1.6):
        self.page.evaluate("y => scrollBy({top: y, behavior: 'smooth'})", distance)
        self.page.wait_for_timeout(seconds * 1000)

    def export(self, target):
        lines, end = ["ffconcat version 1.0"], self.frames[-1][1] + 3
        for (path, start), following in zip(self.frames, [t for _, t in self.frames[1:]] + [end]):
            lines += [f"file '{path.name}'", f"duration {max(following - start, 0.001):.4f}"]
        (self.folder / "danh-sach.txt").write_text("\n".join(lines + [f"file '{self.frames[-1][0].name}'"]), encoding="utf-8")
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-loglevel", "error", "-f", "concat", "-i", "danh-sach.txt", "-vf",
                        "scale=1536:864,fps=30", "-c:v", "libx264", "-preset", "fast", "-crf", "22",
                        "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(target)], cwd=self.folder, check=True)
        return end - self.frames[0][1]


def main():
    app, mailbox = App(), start_mailbox()
    evidence = make_image("tep-loi.png", "ẢNH CHỤP TỆP LỖI\n(dữ liệu mẫu)", (900, 600), "#6b3030")
    playwright = sync_playwright().start()
    browser = playwright.chromium.launch(channel=os.environ.get("E2E_BROWSER", "chrome"), args=["--lang=vi"])
    film = Film()

    def person(email):
        page = login(browser, email)
        state = page.context.storage_state()
        page.context.close()
        context = browser.new_context(viewport={"width": 1536, "height": 864}, locale="vi-VN", storage_state=state, accept_downloads=True)
        context.add_init_script(OVERLAY)
        page = context.new_page()
        page.on("dialog", lambda dialog: dialog.accept())
        page.goto(BASE)
        return page

    def card(small, title, text, seconds=3.2):
        film.on(cards)
        cards.set_content(CARD % (small, title, text))
        cards.wait_for_timeout(seconds * 1000)

    try:
        if SQL_CONNECTION:
            app.seed_sql_server()
        app.start(ReturnWindow="00:30:00")
        cards = browser.new_context(viewport={"width": 1536, "height": 864}).new_page()
        buyer, seller, admin = person(OTHER), person(SELLER_2), person(ADMIN)
        second_book = book_url(buyer, "mat biec")
        buyer.goto(BASE)
        BUYER, SELLER, BOSS = "Người mua", "Người bán", "Quản trị"

        card("ĐỒ ÁN SE310 · NHÓM 2", "BookHaven", "Sàn thương mại điện tử sách giấy và ebook nhiều người bán<br>GVHD: TS. Mai Trọng Khang<br>"
             "<small>ASP.NET Core MVC .NET 10 · Entity Framework Core · SQL Server</small>", 5)

        card("PHẦN 1", "Tìm sách và đặt hàng", "Một lần đặt từ hai shop, thanh toán khi nhận hàng")
        film.on(buyer, BUYER)
        film.say("Trang chủ: sách nổi bật do quản trị chọn, sách mới, sách bán chạy")
        film.look(700)
        film.look(-700, 1)
        search = buyer.locator("header input[name=q]").first
        film.say("Tìm kiếm không cần gõ dấu: “so do” ra “Số đỏ”")
        film.type(search, "so do")
        search.press("Enter")
        buyer.wait_for_load_state()
        film.say("Có thể lọc theo thể loại, định dạng, khoảng giá và sắp xếp")
        film.click(buyer.locator("main a[href^='/sach/']").first)
        film.say("Trang sách: bản giấy và ebook là hai phiên bản, giá và tồn kho riêng")
        film.click(buyer.locator("label.bh-sku", has_text="Sách giấy"))
        film.click(buyer.get_by_role("button", name="Thêm vào giỏ"))
        film.say("Thêm một sách giấy của shop khác")
        buyer.goto(BASE + second_book)
        film.click(buyer.locator("label.bh-sku", has_text="Sách giấy"))
        film.click(buyer.get_by_role("button", name="Thêm vào giỏ"))
        buyer.goto(f"{BASE}/Buyer/Cart")
        film.say("Giỏ hàng gom theo từng shop, chọn được món cần thanh toán")
        buyer.goto(f"{BASE}/Buyer/Checkout")
        film.say("Mỗi shop là một đơn con, có phí vận chuyển riêng")
        for field, value in (("RecipientName", "Trần Thị Mua"), ("Phone", "0900000001"), ("Address", "1 Đường Mẫu, Phường Mẫu, TP. Hồ Chí Minh")):
            film.type(buyer.locator(f"[name='Form.{field}']"), value)
        film.click(buyer.locator("#pm-cod"))
        film.click(buyer.get_by_role("button", name="Đặt hàng"))
        film.say("Đặt hàng thành công: một đơn tổng, hai đơn con, đang chờ người bán xác nhận")
        placed = film.skip(lambda: orders(buyer, 2))
        ids = [order_id for _, order_id in placed]
        film.skip(lambda: time.sleep(3))
        mail = [m for m in MAILS if OTHER in m["to"]][-1]
        film.on(cards)
        cards.set_content(f"<body style='margin:0;background:#3a3128'><p style='font:600 24px Segoe UI;color:#f4d4a1;text-align:center;margin:22px'>Email xác nhận gửi tới người mua</p>"
                          f"<div style='background:#fff;width:760px;margin:auto;height:720px;overflow:hidden'>{mail['html']}</div>")
        cards.wait_for_timeout(4200)

        card("PHẦN 2", "Người bán xử lý đơn", "Xác nhận, sinh mã vận đơn, cập nhật đã giao")
        film.on(seller, SELLER)
        seller.goto(f"{BASE}/Seller")
        film.say("Seller Center: đơn cần xử lý, sách, đánh giá và số dư ví")
        seller.goto(f"{BASE}/Seller/Orders")
        film.say("Đơn quá 48 giờ chưa xác nhận sẽ tự hủy và trả lại kho")
        mine = next(i for i in ids if film.skip(lambda i=i: seller.request.get(f"{BASE}/Seller/Orders/Details/{i}").status) == 200)
        film.on(seller, SELLER)
        film.click(seller.locator(f"a[href*='/Seller/Orders/Details/{mine}']").first)
        film.say("Thu nhập của shop = tiền hàng − hoa hồng sàn − phí thanh toán")
        film.click(seller.get_by_role("button", name="Xác nhận & sinh mã vận đơn"))
        film.say("Đơn sang Đang giao, có mã vận đơn (vận chuyển được mô phỏng)")
        film.click(seller.get_by_role("button", name="đã giao"))
        film.say("Đã giao: người mua nhận được thông báo và email")

        card("PHẦN 3", "Mua và đọc ebook", "Thanh toán online, đọc ngay sau khi trả tiền")
        film.on(buyer, BUYER)
        sodo = film.skip(lambda: book_url(buyer, "so do"))
        film.on(buyer, BUYER)
        buyer.goto(BASE + sodo)
        film.click(buyer.locator("label.bh-sku", has_text="Ebook"))
        film.click(buyer.get_by_role("button", name="Thêm vào giỏ"))
        buyer.goto(f"{BASE}/Buyer/Checkout")
        film.click(buyer.locator("#pm-vnpay"))
        film.say("Giỏ có ebook nên không chọn được thanh toán khi nhận hàng, chỉ còn VNPay")
        film.click(buyer.get_by_role("button", name="Đặt hàng"))
        film.say("Clip dùng trang giả lập VNPay (cùng cách ký và kiểm tra chữ ký), không dùng thẻ thật")
        film.click(buyer.locator("button[name=outcome][value=success]"))
        film.say("Thanh toán thành công, đơn ebook được giao ngay")
        buyer.goto(f"{BASE}/Buyer/Library")
        film.say("Tủ ebook: đọc không giới hạn, tải tối đa 5 lần")
        film.click(buyer.locator("a[href*='/Library/Viewer/']").first)
        buyer.wait_for_timeout(1500)
        film.say("Đọc PDF trong trang web, mỗi lần mở đều kiểm tra quyền")
        ebook_code, ebook_order = film.skip(lambda: orders(buyer, 1))[0]

        card("PHẦN 4", "Đánh giá và đổi trả", "Người bán từ chối thì quản trị phân xử")
        film.on(buyer, BUYER)
        buyer.goto(f"{BASE}/Buyer/Reviews")
        film.say("Chỉ người đã nhận hàng mới được đánh giá, trong 30 ngày")
        film.click(buyer.locator(f"a[href*='/Reviews/Create'][href*='orderId={mine}']").first)
        film.click(buyer.locator("label[for=star5]"))
        film.type(buyer.locator("#Comment"), "Sách đẹp, giao nhanh.")
        film.click(buyer.get_by_role("button", name="Gửi đánh giá"))
        film.say("Đánh giá hiện ngay ở trang sách")
        buyer.goto(f"{BASE}/Buyer/Returns/Create?orderId={ebook_order}")
        film.say("Người mua khiếu nại ebook bị lỗi, kèm ảnh bằng chứng")
        film.type(buyer.locator("#reason"), "Tệp không mở được")
        buyer.set_input_files("#evidenceFiles", evidence)
        film.click(buyer.get_by_role("button", name="Gửi yêu cầu"))
        film.on(seller, SELLER)
        seller.goto(f"{BASE}/Seller/Returns")
        film.click(seller.locator("tbody tr", has_text=ebook_code).locator("a[href*='/Details/']").first)
        film.say("Người bán xem bằng chứng và từ chối, phải ghi lý do")
        film.type(seller.locator("#rejectReason"), "Tệp mở bình thường trên máy của shop")
        film.click(seller.get_by_role("button", name="Từ chối & Chuyển Admin"))
        film.on(admin, BOSS)
        admin.goto(f"{BASE}/Admin/Disputes")
        film.click(admin.locator("tbody tr", has_text=ebook_code).locator("a[href*='/Details/']").first)
        film.say("Quản trị xem ý kiến hai bên rồi quyết định")
        film.click(admin.locator("#buyerWins"))
        film.type(admin.locator("#adminNote"), "Ảnh cho thấy tệp lỗi")
        film.click(admin.get_by_role("button", name="Lưu quyết định"))
        film.on(buyer, BUYER)
        buyer.goto(f"{BASE}/Buyer/Library")
        film.say("Đã hoàn tiền: quyền đọc bị thu hồi, ebook không còn trong tủ")

        card("PHẦN 5", "Kiểm duyệt", "Sách và shop đều phải được quản trị duyệt")
        film.on(admin, BOSS)
        admin.goto(f"{BASE}/Admin/ProductApprovals")
        film.say("Sách mới hoặc có tệp ebook mới đều vào danh sách chờ duyệt")
        film.click(admin.locator("a[href*='/ProductApprovals/Details/']").first)
        film.say("Xem thông tin, phiên bản, tệp PDF và giấy tờ quyền phân phối trước khi duyệt")
        film.look(500)
        film.look(-500, 1)
        film.click(admin.get_by_role("button", name="Duyệt sách"))
        film.say("Duyệt xong, sách hiện ngay trên sàn")
        admin.goto(f"{BASE}/Admin/ProductApprovals")
        film.click(admin.locator("a[href*='/ProductApprovals/Details/']").first)
        film.type(admin.locator("#rejectNote"), "Mô tả quá ngắn, cần bổ sung")
        film.click(admin.get_by_role("button", name="Từ chối sách"))
        film.say("Từ chối phải có lý do, người bán nhận qua thông báo và email")
        admin.goto(f"{BASE}/Admin/SellerApprovals")
        film.click(admin.locator("a[href*='/SellerApprovals/Details/']").first)
        film.say("Hồ sơ mở shop: mã số thuế, giấy tờ, tài khoản nhận tiền")
        film.click(admin.get_by_role("button", name="Duyệt hồ sơ"))
        film.say("Duyệt xong, tài khoản có quyền người bán")

        film.skip(lambda: app.restart(ReturnWindow="00:00:01"))
        card("PHẦN 6", "Dòng tiền", "Hết hạn đổi trả (7 ngày, rút ngắn khi quay) thì tiền mới vào ví người bán")
        film.on(admin, BOSS)
        admin.goto(f"{BASE}/Admin/Jobs")
        film.say("Tác vụ nền tự hủy đơn quá hạn, hoàn tất đơn và ghi nhận hoàn tiền")
        film.click(admin.locator("form:has(input[value='completion']) button"))
        film.say("Đơn hết hạn đổi trả chuyển sang Hoàn tất")
        film.on(seller, SELLER)
        seller.goto(f"{BASE}/Seller/Finance")
        film.say("Tiền vào ví, có sao kê từng đơn")
        film.look(450)
        film.type(seller.locator("#PayoutForm_Amount"), "50000")
        film.type(seller.locator("#PayoutForm_BankAccountInfo"), "Ngân hàng Mẫu - 0000123456 - NHA SACH MAU")
        film.click(seller.get_by_role("button", name="Gửi yêu cầu"))
        film.say("Đã gửi yêu cầu rút 50.000 ₫. Rút quá số dư sẽ bị chặn")
        film.on(admin, BOSS)
        admin.goto(f"{BASE}/Admin/Payouts")
        film.click(admin.get_by_role("button", name="Duyệt & Đánh dấu Đã chi trả").first)
        film.say("Quản trị chi trả, ví người bán bị trừ đúng một lần")
        admin.goto(f"{BASE}/Admin/Fees")
        film.say("Mức phí cấu hình được theo thể loại, đơn cũ giữ mức phí lúc đặt")
        admin.goto(f"{BASE}/Admin")
        film.say("Dashboard: GMV, số đơn, doanh thu sàn và số người bán", 5)

        card("BOOKHAVEN · NHÓM 2", "Cảm ơn thầy và các bạn đã xem", "Mọi tài khoản, đơn hàng và giấy tờ trong clip là dữ liệu giả", 4)
        film.off()
    finally:
        browser.close()
        playwright.stop()
        app.stop()
        mailbox.stop()
    target = SHOTS / "demo-bookhaven-nhom-2.mp4"
    print(f"{film.export(target):.0f} giây, {len(film.frames)} khung hình, {target.stat().st_size / 1e6:.1f} MB: {target}")


if __name__ == "__main__":
    SHOTS.mkdir(parents=True, exist_ok=True)
    WORK.mkdir(parents=True, exist_ok=True)
    sys.exit(main())
