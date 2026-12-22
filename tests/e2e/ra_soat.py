"""Rà soát như người dùng thật: thao tác ít gặp, dữ liệu xấu, hai cửa sổ cùng lúc, và mở mọi trang theo từng vai trò. Cách chạy: xem README.md cùng thư mục."""
import contextlib
import html
import os
import re
import sys
import time
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import Error as PlaywrightError, sync_playwright

from chuc_nang import main_text, paper_row, raw_submit
from harness import BASE, PASSWORD, SHOTS, SQL_CONNECTION, WORK, App, case, make_image, query, save_results, shot, start_mailbox
from tron_luong import ADMIN, OTHER, PDF, SELLER_2, add_to_cart, alert, balance, book_url, check, checkout, login, orders, pay, register, run_job, seller_step, status

BUYER = "rasoat.e2e@bookhaven.local"
NEW_PASSWORD = PASSWORD + "Moi1!"
# Chữ tiếng Anh hay lọt từ thư viện hoặc thông báo lỗi mặc định.
ENGLISH = re.compile(r"\b(The field|field is required|is not valid|must be a|Log in|Log out|Sign in|Register as|Forgot your|Two-factor|Personal data|Submit|Password|Remember me|"
                     r"Not Found|Bad Request|An error occurred|Development Mode|Welcome|Loading|Undefined|NaN|null)\b")
S = {}


def product_id(url):
    return re.search(r"-(\d+)$", url).group(1)


def route(url):
    """Gộp các địa chỉ cùng một trang (khác mã số, khác tham số) để không phải mở hàng trăm sách giống nhau."""
    parts = urlsplit(url)
    path = re.sub(r"/sach/[^/]+", "/sach/*", re.sub(r"/\d+(?=/|$)", "/*", parts.path)).rstrip("/")
    return path + "?" + ",".join(sorted({p.split("=")[0] for p in parts.query.split("&") if p}))


def crawl(page, start, samples=2, limit=90):
    """Đi theo mọi liên kết trong app như người dùng bấm. Trả về (số trang, danh sách lỗi)."""
    queue, seen, visited, problems, errors = list(start), {}, set(), [], []
    page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.on("response", lambda r: errors.append(f"{r.status} {r.url}") if r.status >= 400 and r.request.resource_type != "document" else None)
    while queue and len(visited) < limit:
        path = queue.pop(0)
        key = route(path)
        if path in visited or seen.get(key, 0) >= samples:
            continue
        seen[key] = seen.get(key, 0) + 1
        visited.add(path)
        errors.clear()
        response = page.goto(BASE + path)
        if response.status >= 400:
            problems.append(f"{path}: mã {response.status}")
            continue
        if "text/html" not in response.headers.get("content-type", ""):
            continue   # ảnh, PDF: mở được là đủ
        text = page.locator("body").inner_text()
        if found := ENGLISH.search(text):
            problems.append(f"{path}: chữ tiếng Anh \"{found.group(0)}\"")
        if re.search(r"\b(BUY|SEL|ADM|BR|NFR)-\d\d\b", text):
            problems.append(f"{path}: hiện mã yêu cầu")
        if not page.title().strip() or page.locator("h1").count() != 1:
            problems.append(f"{path}: {page.locator('h1').count()} thẻ h1, tiêu đề \"{page.title()}\"")
        page.evaluate("document.querySelectorAll('img[loading=lazy]').forEach(i => i.loading = 'eager')")
        with contextlib.suppress(PlaywrightError):   # khung xem PDF của Chrome có thể không bao giờ "yên"
            page.wait_for_load_state("networkidle", timeout=3000)
        broken = page.evaluate("[...document.images].filter(i => i.complete && !i.naturalWidth && i.getAttribute('src')).map(i => i.src)")
        problems += [f"{path}: ảnh hỏng {src}" for src in broken[:2]] + [f"{path}: {e}" for e in errors[:3]]
        page.set_viewport_size({"width": 360, "height": 800})
        extra = page.evaluate("document.documentElement.scrollWidth - document.documentElement.clientWidth")
        page.set_viewport_size({"width": 1366, "height": 850})
        if extra > 0:
            problems.append(f"{path}: tràn ngang {extra}px ở 360px")
        for href in page.evaluate("[...document.querySelectorAll('a[href]')].filter(a => !a.hasAttribute('download')).map(a => a.href)"):
            if href.startswith(BASE):
                queue.append(href[len(BASE):].split("#")[0] or "/")
    return len(visited), problems


def main():
    app, mailbox = App(), start_mailbox()
    evidence = make_image("bang-chung-rs.png", "ẢNH MẪU", (800, 600), "#6b3030")
    playwright = sync_playwright().start()
    browser = playwright.chromium.launch(channel=os.environ.get("E2E_BROWSER", "chrome"), args=["--lang=vi"])
    try:
        if SQL_CONNECTION:
            app.seed_sql_server()
        app.start(ReturnWindow="00:30:00")
        admin, seller, buyer = login(browser, ADMIN), login(browser, SELLER_2), register(browser, BUYER, "Phạm Thị Rà Soát")
        buyer.click("#registerSubmit")
        buyer.wait_for_url(lambda url: "/Register" not in url)
        sodo = book_url(buyer, "so do")

        @case("RS-01", "BUY-01", "Sửa hồ sơ và đổi mật khẩu", "Lưu tên, số điện thoại; sai mật khẩu cũ bị chặn; đổi xong đăng nhập bằng mật khẩu mới")
        def _(shots):
            buyer.goto(f"{BASE}/Identity/Account/Manage")
            buyer.fill("#Input_FullName", "Phạm Thị Đổi Tên")
            buyer.fill("#Input_PhoneNumber", "123")
            raw_submit(buyer, "#profile-form")
            check(buyer.locator(".field-validation-error").count() > 0, "Số điện thoại sai vẫn được nhận")
            buyer.fill("#Input_PhoneNumber", "0900000009")
            with buyer.expect_navigation():
                buyer.press("#Input_PhoneNumber", "Enter")
            check(query("select FullName, PhoneNumber from AspNetUsers where Email = ?", BUYER)[0] == ("Phạm Thị Đổi Tên", "0900000009"), "Chưa lưu hồ sơ")
            shots.append(shot(buyer, "rs-01-ho-so"))

            def change(old, new):
                buyer.goto(f"{BASE}/Identity/Account/Manage/ChangePassword")
                buyer.fill("#Input_OldPassword", old)
                buyer.fill("#Input_NewPassword", new)
                buyer.fill("#Input_ConfirmPassword", new)
                with buyer.expect_navigation():
                    buyer.locator("#change-password-form button").click()
            change("Sai-mat-khau-1!", NEW_PASSWORD)
            check("Mật khẩu" in buyer.locator(".text-danger").first.inner_text(), "Sai mật khẩu cũ mà không báo")
            change(PASSWORD, NEW_PASSWORD)
            check(buyer.locator(".alert-success").count() == 1, "Không đổi được mật khẩu")
            shots.append(shot(buyer, "rs-01-doi-mat-khau"))
            page = login(browser, None)
            for password, inside in ((PASSWORD, False), (NEW_PASSWORD, True)):
                page.goto(f"{BASE}/Identity/Account/Login")
                page.fill("#Input_Email", BUYER)
                page.fill("#Input_Password", password)
                page.click("#login-submit")
                page.wait_for_load_state()
                check(("/Account/Login" not in page.url) == inside, f"Đăng nhập bằng mật khẩu {'mới' if inside else 'cũ'}: {page.url}")

        @case("RS-02", "NFR-06, NFR-12", "Mở các trang có sẵn của thư viện đăng nhập mà nhóm không dùng", "Trả 404, không hiện trang tiếng Anh, không xóa được tài khoản")
        def _(shots):
            for path in ("Manage/DeletePersonalData", "Manage/TwoFactorAuthentication", "Manage/Email", "ForgotPassword", "ResendEmailConfirmation", "ExternalLogin"):
                code = buyer.goto(f"{BASE}/Identity/Account/{path}").status
                check(code == 404, f"{path}: mã {code}")
            shots.append(shot(buyer, "rs-02-khong-tim-thay"))

        @case("RS-03", "NFR-06", "Gõ tham số lạ trên thanh địa chỉ", "Không trang nào lỗi 500")
        def _(shots):
            huge = "2147483647"
            paths = [(buyer, f"/Buyer/Catalog?page={huge}"), (buyer, "/Buyer/Catalog?page=-5&minPrice=-1&maxPrice=99999999999999999999&sort=bay-ba&format=9"),
                     (buyer, "/Buyer/Catalog?q=" + "a" * 1500), (buyer, "/Buyer/Catalog?q=%25_%5B%27%22%3Cscript%3E"), (buyer, f"/Buyer/Orders?page={huge}&status=abc"),
                     (buyer, f"/Notifications?page={huge}"), (buyer, "/Buyer/Orders/Details/abc"), (buyer, f"/Buyer/Orders/Details/{huge}"), (buyer, "/sach/khong-co-999999"),
                     (buyer, "/Buyer/Returns/Create?orderId=999999"), (buyer, "/Buyer/Reviews/Create?orderId=1&productId=1"), (buyer, "/Buyer/Library/File/999999"),
                     (buyer, "/Buyer/Payment/VnPayReturn"), (buyer, "/Buyer/Payment/VnPayReturn?vnp_TxnRef=x&vnp_SecureHash=abc"), (buyer, "/Buyer/Payment/VnPayIpn?vnp_Amount=1"),
                     (buyer, "/khong-co-trang-nay"), (seller, f"/Seller/Orders?Page={huge}&Status=xyz"), (seller, f"/Seller/Products?page={huge}"), (seller, f"/Seller/Reviews?page={huge}"),
                     (seller, "/Seller/Products/Edit/999999"), (seller, f"/Seller/Finance?page={huge}"), (admin, f"/Admin/Orders?page={huge}&from=0001-01-01&to=9999-12-31"),
                     (admin, "/Admin?from=9999-12-31&to=0001-01-01"), (admin, "/Admin?month=99999"), (admin, f"/Admin/ProductApprovals?page={huge}"), (admin, f"/Admin/SellerApprovals?page={huge}"),
                     (admin, f"/Admin/Payouts?page={huge}"), (admin, f"/Admin/Disputes?page={huge}"), (admin, "/Admin/Orders/Details/999999"), (admin, "/Admin/Content/EditPage?slug=khong-co")]
            broken = [f"{path[:60]}: {code}" for page, path in paths if (code := page.goto(BASE + path).status) >= 500]
            check(not broken, "; ".join(broken))
            return f"{len(paths)} địa chỉ, không lỗi 500"

        @case("RS-04", "BUY-07, BR-05", "Thêm số lượng cực lớn, bằng 0, số âm, chữ", "Bị chặn, giỏ không đổi, tiếng Việt")
        def _(shots):
            buyer.goto(BASE + sodo)
            token = buyer.locator("form[action*='/Cart/Add'] input[name=__RequestVerificationToken]").first.get_attribute("value")
            form = buyer.locator("form[action*='/Cart/Add']").first
            sku = query("select Id from Skus where ProductId = ? and Format = 'Physical'", int(product_id(sodo)))[0][0]
            check(form.count() == 1, "Không thấy form thêm giỏ")
            name = form.evaluate("f => [...f.elements].map(e => e.name).filter(n => /sku/i.test(n))[0]")
            for quantity in ("2147483647", "0", "-3", "abc", "99999999999999"):
                answer = buyer.request.post(f"{BASE}/Buyer/Cart/Add", form={"__RequestVerificationToken": token, name: str(sku), "quantity": quantity})
                check(answer.ok and "alert-danger" in answer.text(), f"Số lượng {quantity}: mã {answer.status}, không báo lỗi")
                check(quantity[-1].isdigit() and len(quantity) < 11 or "Số lượng không hợp lệ" in html.unescape(answer.text()), f"Số lượng {quantity}: thông báo khác")
            left = query("select coalesce(sum(i.Quantity),0) from CartItems i join AspNetUsers u on u.Id = i.BuyerId where u.Email = ?", BUYER)[0][0]
            check(left == 0, f"Giỏ có {left} cuốn")

        @case("RS-05", "BUY-08, BR-05", "Hai cửa sổ cùng bấm Đặt hàng cho một giỏ", "Chỉ tạo một đơn tổng, kho trừ một lần")
        def _(shots):
            buyer.goto(f"{BASE}/Buyer/Cart")
            while buyer.get_by_role("button", name="Xóa").count():
                buyer.get_by_role("button", name="Xóa").first.click()
                buyer.wait_for_load_state()
            stock = lambda: query("select Stock from Skus where ProductId = ? and Format = 'Physical'", int(product_id(sodo)))[0][0]
            before = stock()
            add_to_cart(buyer, sodo, "Sách giấy")
            second = buyer.context.new_page()
            for page in (buyer, second):
                page.goto(f"{BASE}/Buyer/Checkout")
                for field, value in (("RecipientName", "Phạm Thị Rà Soát"), ("Phone", "0900000009"), ("Address", "9 Đường Mẫu, Phường Mẫu")):
                    page.fill(f"[name='Form.{field}']", value)
                page.check("#pm-cod")
            for page in (buyer, second):
                page.get_by_role("button", name="Đặt hàng").click(no_wait_after=True)
            for page in (buyer, second):
                page.wait_for_load_state()
            time.sleep(1)
            count = query("select count(*) from OrderGroups g join AspNetUsers u on u.Id = g.BuyerId where u.Email = ?", BUYER)[0][0]
            shots.append(shot(second, "rs-05-cua-so-thu-hai"))
            second.close()
            check(count == 1 and stock() == before - 1, f"{count} đơn, kho {before} → {stock()}")
            S["cod"] = orders(buyer, 1)[0]

        @case("RS-06", "BR-02, BR-07, SEL-06", "Người mua hủy đơn đã trả tiền online", "Đơn Chờ hoàn tiền rồi Đã hoàn tiền sau khi chạy ghi nhận hoàn tiền; kho cộng lại; ví người bán không đổi")
        def _(shots):
            money = balance(seller)
            add_to_cart(buyer, sodo, "Sách giấy")
            checkout(buyer, "vnpay")
            pay(buyer)
            code, order_id = orders(buyer, 1)[0]
            buyer.goto(f"{BASE}/Buyer/Orders/Details/{order_id}")
            buyer.locator("summary", has_text="Hủy đơn").click()
            buyer.fill("#reason", "Đặt nhầm")
            buyer.get_by_role("button", name="Xác nhận hủy đơn").click()
            buyer.wait_for_load_state()
            read = lambda: query("select Status, RefundStatus from Orders where Id = ?", int(order_id))[0]
            check(read()[1] == "Pending", f"Trạng thái hoàn tiền {read()}")
            check("hoàn tiền" in main_text(buyer).lower(), "Người mua không thấy thông tin hoàn tiền")
            shots.append(shot(buyer, "rs-06-cho-hoan-tien", full=True))
            run_job(admin, "refund")
            shots.append(shot(admin, "rs-06-job-hoan-tien", full=True))
            check(read()[1] == "Done", f"Sau khi chạy job: {read()}")
            check(balance(seller) == money, "Ví người bán bị đổi")
            buyer.goto(f"{BASE}/Buyer/Orders/Details/{order_id}")
            shots.append(shot(buyer, "rs-06-da-hoan-tien", full=True))

        @case("RS-07", "BUY-11, ADM-05", "Đơn đang đổi trả mở ở trang Đơn hàng toàn sàn", "Không đổi trạng thái được ở đây, có liên kết sang Tranh chấp; chưa quá hạn thì chờ người bán")
        def _(shots):
            code, order_id = S["cod"]
            seller_step(seller, order_id, "Xác nhận & sinh mã vận đơn")
            seller_step(seller, order_id, "đã giao")
            buyer.goto(f"{BASE}/Buyer/Returns/Create?orderId={order_id}")
            buyer.fill("#reason", "Sách in thiếu trang")
            buyer.set_input_files("#evidenceFiles", evidence)
            buyer.get_by_role("button", name="Gửi yêu cầu").click()
            buyer.wait_for_load_state()
            admin.goto(f"{BASE}/Admin/Orders/Details/{order_id}")
            check(admin.locator("form[action*='/Orders/Transition/'] button", has_text=re.compile("Hoàn t|hoàn tiền")).count() == 0, "Vẫn hoàn tiền tắt được ở trang Đơn hàng")
            shots.append(shot(admin, "rs-07-don-dang-doi-tra", full=True))
            check(admin.locator("a[href*='/Admin/Disputes/Details/']").count() == 0, "Người bán còn trong hạn phản hồi mà Admin đã phân xử được")
            app.restart(ReturnWindow="00:30:00", ReturnResponseTimeout="00:00:01")
            admin.reload()
            admin.locator("a[href*='/Admin/Disputes/Details/']").first.click()
            admin.wait_for_load_state()
            admin.check("#buyerWins")
            admin.fill("#adminNote", "Người bán không phản hồi")
            shots.append(shot(admin, "rs-07-nguoi-ban-im-lang", full=True))
            admin.get_by_role("button", name="Lưu quyết định").click()
            admin.wait_for_load_state()
            check(status(buyer, order_id) == "Đã hoàn tiền", "Chưa hoàn tiền")

        @case("RS-08", "BR-03, BUY-08", "Trả tiền sau khi đơn đã tự hủy vì quá hạn", "Báo rõ sẽ hoàn tiền; đơn vẫn hủy; tải lại trang không ghi nhận 2 lần")
        def _(shots):
            app.restart(ReturnWindow="00:30:00", PaymentTimeout="00:00:01")
            add_to_cart(buyer, sodo, "Sách giấy")
            checkout(buyer, "vnpay")
            time.sleep(1.5)
            run_job(admin, "payment")
            pay(buyer)
            text = main_text(buyer)
            shots.append(shot(buyer, "rs-08-tra-tien-tre"))
            check("hoàn lại" in text and "thành công. Đơn hàng đã được chuyển" not in text, text[:200])
            buyer.reload()
            check("hoàn lại" in main_text(buyer), "Tải lại trang thì báo khác")
            code, order_id = orders(buyer, 1)[0]
            check(query("select Status, RefundStatus from Orders where Id = ?", int(order_id))[0] == ("Cancelled", "Pending"), "Đơn không ở trạng thái hủy, chờ hoàn tiền")
            run_job(admin, "refund")
            app.restart(ReturnWindow="00:30:00")

        @case("RS-09", "SEL-11, BR-17, ADM-02", "Người bán thay PDF khi đã có người mua", "Người mua đọc bản đã duyệt tới khi Admin duyệt bản mới; khách mới không mua được trong lúc chờ")
        def _(shots):
            add_to_cart(buyer, sodo, "Ebook")
            checkout(buyer, "vnpay")
            pay(buyer)
            buyer.goto(f"{BASE}/Buyer/Library")
            viewer = buyer.locator("a[href*='/Library/Viewer/']").first.get_attribute("href")
            read = lambda: buyer.request.get(BASE + viewer.replace("Viewer", "File"))
            old = read().body()
            new_pdf = WORK / "ban-moi.pdf"
            new_pdf.write_bytes(Path(PDF).read_bytes() + b"\n% ban moi\n")
            seller.goto(f"{BASE}/Seller/Products/Edit/{product_id(sodo)}")
            seller.set_input_files("input[name=pdfFile]", str(new_pdf))
            seller.get_by_role("button", name="Cập nhật tệp").click()
            seller.wait_for_load_state()
            shots.append(shot(seller, "rs-09-thay-pdf", full=True))
            check(read().status == 200 and read().body() == old, "Người mua đọc phải tệp chưa duyệt hoặc mất tệp")
            guest = login(browser, None)
            check(guest.goto(BASE + sodo).status == 404, "Sách chờ duyệt vẫn mở được")
            admin.goto(f"{BASE}/Admin/ProductApprovals/Details/{product_id(sodo)}")
            shots.append(shot(admin, "rs-09-admin-xem-ban-moi", full=True))
            admin.get_by_role("button", name="Duyệt", exact=False).first.click()
            admin.wait_for_load_state()
            check(read().body() == new_pdf.read_bytes(), "Duyệt xong người mua vẫn đọc bản cũ")

        @case("RS-10", "BUY-18", "Mua lại ebook đã có", "Bị chặn, báo đã có trong Tủ sách")
        def _(shots):
            add_to_cart(buyer, sodo, "Ebook")
            message = alert(buyer)
            shots.append(shot(buyer, "rs-10-mua-lai-ebook"))
            check("đã có ebook" in message, message)
            return message

        @case("RS-11", "SEL-02, BR-05", "Người bán lưu tồn kho cũ khi vừa có đơn mới; hai cửa sổ cùng sửa", "Không ghi đè số cuốn vừa bán, báo tải lại")
        def _(shots):
            product = product_id(sodo)
            seller.goto(f"{BASE}/Seller/Products/Edit/{product}")
            form = paper_row(seller)
            shown = int(seller.locator(f"#{form}-stock").input_value())
            add_to_cart(buyer, sodo, "Sách giấy", 2)
            checkout(buyer, "cod")
            S["stock_order"] = orders(buyer, 1)[0]
            seller.fill(f"#{form}-stock", str(shown + 10))
            seller.locator(f"#{form} button").click()
            seller.wait_for_load_state()
            stock = query("select Stock from Skus where ProductId = ? and Format = 'Physical'", int(product))[0][0]
            shots.append(shot(seller, "rs-11-ton-kho-da-doi"))
            check(seller.locator(".alert-danger").count() == 1 and stock == shown - 2, f"Hiện {shown}, bán 2, lưu {shown + 10}, kho thành {stock}")
            return alert(seller)

        @case("RS-12", "SEL-02", "Ảnh bìa 3 MB và ảnh 30 MB", "Trình duyệt báo ngay; gửi thẳng lên server cũng bị từ chối, không lỗi 500")
        def _(shots):
            big, huge = WORK / "bia-3mb.png", WORK / "bia-30mb.png"
            image = Path(evidence).read_bytes()
            big.write_bytes(image + b"\0" * 3 * 1024 * 1024)
            huge.write_bytes(image + b"\0" * 30 * 1024 * 1024)
            url = f"{BASE}/Seller/Products/Edit/{product_id(sodo)}"
            seller.goto(url)
            seller.set_input_files("#coverFile", str(big))
            check("vượt quá 2 MB" in seller.locator("#coverFile").evaluate("e => e.validationMessage"), "Trình duyệt không báo ảnh quá cỡ")
            shots.append(shot(seller, "rs-12-anh-qua-co"))
            raw_submit(seller, "form[enctype]:has(#coverFile)")
            check(seller.locator(".text-danger, .alert-danger").filter(has_text=re.compile("2 MB")).count() > 0, "Server không báo ảnh quá cỡ")
            token = seller.locator("input[name=__RequestVerificationToken]").first.get_attribute("value")
            try:
                code = seller.request.post(url, multipart={"__RequestVerificationToken": token, "coverFile": {"name": "a.png", "mimeType": "image/png", "buffer": huge.read_bytes()}}).status
                check(400 <= code < 500, f"Ảnh 30 MB: mã {code}")
            except PlaywrightError:
                pass  # server ngắt kết nối giữa chừng, không đọc hết 30 MB: cũng là từ chối

        @case("RS-13", "ADM-09", "Tạo trang chính sách trùng đường dẫn", "Bị chặn, trang cũ giữ nguyên nội dung")
        def _(shots):
            slug, content = query("select min(Slug), min(Content) from StaticPages where Slug = (select min(Slug) from StaticPages)")[0]
            admin.goto(f"{BASE}/Admin/Content/EditPage")
            for field, value in (("Slug", slug), ("Title", "Trang ghi đè"), ("Content", "Nội dung ghi đè")):
                admin.fill(f"#{field}", value)
            admin.get_by_role("button", name="Lưu").click()
            admin.wait_for_load_state()
            shots.append(shot(admin, "rs-13-trung-duong-dan"))
            check(query("select Content from StaticPages where Slug = ?", slug)[0][0] == content, "Trang cũ bị ghi đè")
            check("Đã có trang" in admin.locator(".text-danger").first.inner_text(), "Không báo trùng đường dẫn")

        @case("RS-14", "ADM-02", "Người bán sửa sách khi Admin đang xem để duyệt", "Admin bị báo nội dung đã đổi, sách chưa được duyệt")
        def _(shots):
            title = "Sách sửa lúc duyệt (E2E)"
            seller.goto(f"{BASE}/Seller/Products/Create")
            seller.fill("#Form_Title", title)
            seller.select_option("#Form_CategoryId", index=1)
            seller.locator("[name$='.Author']").fill("Tác giả Mẫu")
            seller.check("#Form_IsPublished")
            seller.check("#Form_IncludePhysical")
            for field, value in (("PhysicalSkuName", "Bìa mềm"), ("PhysicalPrice", "90000"), ("PhysicalStock", "5")):
                seller.fill(f"#Form_{field}", value)
            seller.uncheck("#Form_IncludeEbook")
            seller.get_by_role("button", name="Lưu & tạo sách").click()
            seller.wait_for_load_state()
            product = query("select Id from Products where Title = ?", title)[0][0]
            admin.goto(f"{BASE}/Admin/ProductApprovals/Details/{product}")
            seller.goto(f"{BASE}/Seller/Products/Edit/{product}")
            seller.locator("[name$='.Description']").fill("Mô tả vừa đổi.")
            seller.get_by_role("button", name="Lưu thay đổi").click()
            seller.wait_for_load_state()
            approve = admin.get_by_role("button", name="Duyệt", exact=False).first
            approve.click()
            admin.wait_for_load_state()
            shots.append(shot(admin, "rs-14-noi-dung-da-doi"))
            state = query("select ModerationStatus from Products where Id = ?", product)[0][0]
            check(state == "Pending", f"Sách thành {state}")
            return alert(admin)

        @case("RS-15", "SEL-04, ADM-04", "Bấm Quay lại rồi xác nhận đơn lần hai", "Chỉ có một mã vận đơn, báo trạng thái đã đổi")
        def _(shots):
            order_id = S["stock_order"][1]
            seller.goto(f"{BASE}/Seller/Orders/Details/{order_id}")
            second = seller.context.new_page()
            second.goto(f"{BASE}/Seller/Orders/Details/{order_id}")
            for page in (seller, second):
                page.get_by_role("button", name="Xác nhận & sinh mã vận đơn").click()
                page.wait_for_load_state()
            check(query("select count(*) from Shipments where OrderId = ?", int(order_id))[0][0] == 1, "Tạo nhiều vận đơn")
            check(second.locator(".alert-danger, .alert-warning").count() > 0, "Lần bấm thứ hai không báo gì")
            shots.append(shot(second, "rs-15-xac-nhan-lan-hai"))
            second.close()

        @case("RS-16", "NFR-06", "Đăng xuất rồi bấm Quay lại, gửi form cũ", "Phải đăng nhập lại, dữ liệu không đổi")
        def _(shots):
            page = login(browser, OTHER)
            page.goto(f"{BASE}/Buyer/Orders")
            stale = page.context.new_page()
            stale.goto(BASE + sodo)
            with page.expect_navigation():
                page.locator("form[action*='/Logout'] button").first.evaluate("b => b.form.requestSubmit(b)")
            page.goto(f"{BASE}/Buyer/Orders")
            check("/Account/Login" in page.url, page.url)
            with stale.expect_navigation():
                stale.get_by_role("button", name="Thêm vào giỏ").click()
            shots.append(shot(stale, "rs-16-form-cu"))
            check("/Account/Login" in stale.url or stale.locator("a", has_text="Đăng nhập").count() > 0, stale.url)

        for number, (name, email, start) in enumerate((("khách", None, ["/", "/Buyer/Catalog", "/Identity/Account/Login", "/Identity/Account/Register"]),
                                                      ("người mua", OTHER, ["/", "/Buyer/Orders", "/Buyer/Library", "/Buyer/Returns", "/Identity/Account/Manage"]),
                                                      ("người bán", SELLER_2, ["/Seller", "/Seller/Products", "/Seller/Orders", "/Seller/Returns", "/Seller/Finance"]),
                                                      ("quản trị", ADMIN, ["/Admin", "/Admin/Orders", "/Admin/Disputes", "/Admin/Jobs", "/Admin/Content/Featured"]))):
            @case(f"RS-{17 + number}", "NFR-11, NFR-12", f"Bấm mọi liên kết với vai {name}",
                  "Không trang lỗi, không ảnh hỏng, không lỗi console, không chữ tiếng Anh, không tràn ngang ở 360px")
            def _(shots):
                count, problems = crawl(login(browser, email), start)
                check(not problems, f"{count} trang, {len(problems)} lỗi: " + "; ".join(problems[:25]))
                return f"{count} trang, không có lỗi"

        @case("RS-21", "NFR-06", "Đọc nhật ký của app sau khi chạy hết các ca", "Không có lỗi chưa xử lý")
        def _(shots):
            app.log.flush()
            log = (WORK / "app.log").read_text(encoding="utf-8", errors="replace")
            failures = re.findall(r"(?:^fail:|Unhandled exception).*(?:\n .*){0,2}", log, re.M)
            check(not failures, f"{len(failures)} lỗi: " + " | ".join(f.replace("\n", " ")[:260] for f in failures[:5]))
    finally:
        browser.close()
        playwright.stop()
        app.stop()
        mailbox.stop()
    return save_results("ket-qua-ra-soat.json")


if __name__ == "__main__":
    SHOTS.mkdir(parents=True, exist_ok=True)
    WORK.mkdir(parents=True, exist_ok=True)
    sys.exit(0 if main() else 1)
