"""P5-08: test từng chức năng và các trường hợp bị chặn ngoài luồng chính. Cách chạy: xem README.md cùng thư mục."""
import os
import re
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen

from playwright.sync_api import expect, sync_playwright

from harness import BASE, MAILS, PAGES, PASSWORD, SHOTS, SQL_CONNECTION, WORK, App, case, make_image, query, save_results, shot, start_mailbox
from tron_luong import ADMIN, OTHER, SELLER_2, add_to_cart, alert, balance, book_url, check, checkout, expect_notice, login, orders, pay, register, run_job, seller_step, status

SHOP_TEST, PENDING, NEW = "seller.test@bookhaven.local", "pending.test@bookhaven.local", "shopmoi.e2e@bookhaven.local"
S = {}


def raw_submit(page, selector):
    """Gửi form bỏ qua kiểm tra phía trình duyệt, để thử kiểm tra phía server."""
    with page.expect_navigation():
        page.locator(selector).first.evaluate("form => HTMLFormElement.prototype.submit.call(form)")


def main_text(page):
    return page.locator("main").inner_text()


def fill_address(page, name, street):
    page.goto(f"{BASE}/Buyer/Addresses/Create")
    for field, value in (("RecipientName", name), ("Phone", "0900000002"), ("Province", "TP. Hồ Chí Minh"), ("Ward", "Phường Mẫu"), ("Street", street)):
        page.fill(f"#Form_{field}", value)
    page.get_by_role("button", name="Lưu địa chỉ").click()
    page.wait_for_load_state()


def fill_shop(page, document, name="Shop Mới E2E", tax="0123456789", account="0000999999"):
    page.goto(f"{BASE}/Buyer/ShopRegistration")
    for field, value in (("Name", name), ("TaxCode", tax), ("BankName", "Ngân hàng Mẫu"), ("BankAccountNumber", account), ("BankAccountHolder", "CHU SHOP MAU")):
        page.fill(f"#Form_{field}", value)
    if document:
        page.set_input_files("#Form_Document", document)
    page.check("#Form_AgreeTerms")


def paper_row(page):
    """Mã form của dòng phiên bản sách giấy trong bảng phiên bản."""
    return page.locator("tr", has_text="dòng đơn hàng").filter(has=page.locator("option[value=Physical][selected]")).first.locator("form[action*='UpdateSku']").get_attribute("id")


def open_seller_request(page, name):
    page.goto(f"{BASE}/Admin/SellerApprovals?all=true")
    page.locator("tbody tr", has_text=name).locator("a[href*='/SellerApprovals/Details/']").first.click()
    page.wait_for_load_state()


def main():
    app, mailbox = App(), start_mailbox()
    document = make_image("giay-to-2.png", "GIẤY TỜ MẪU\nDữ liệu giả", (900, 560), "#555555")
    playwright = sync_playwright().start()
    browser = playwright.chromium.launch(channel=os.environ.get("E2E_BROWSER", "chrome"), args=["--lang=vi"])
    try:
        if SQL_CONNECTION:
            app.seed_sql_server()
        app.start(ReturnWindow="00:00:01")
        admin, buyer, guest, seller = login(browser, ADMIN), login(browser, OTHER), login(browser, None), login(browser, SELLER_2)

        @case("FN-01", "BUY-01", "Đăng ký với dữ liệu sai", "Báo đúng lỗi, không tạo tài khoản")
        def _(shots):
            page = login(browser, None)
            page.goto(f"{BASE}/Identity/Account/Register")
            raw_submit(page, "form#registerForm, form:has(#registerSubmit)")
            check("/Register" in page.url and "Bạn cần đồng ý" in page.content(), "Bỏ trống mà không báo lỗi")
            page = register(browser, OTHER, "Trùng Email")
            page.click("#registerSubmit")
            page.wait_for_load_state()
            check("đã được sử dụng" in page.content(), "Không báo email đã dùng")
            shots.append(shot(page, "fn-01-dang-ky-trung-email"))
            for first, second, message in (("Aa1!567", "Aa1!567", "8 ký tự"), ("aaaaaaa1!", "aaaaaaa1!", "chữ hoa"), (PASSWORD, PASSWORD + "x", "không khớp")):
                page = register(browser, "sai.e2e@bookhaven.local", "Nhập Sai")
                page.fill("#Input_Password", first)
                page.fill("#Input_ConfirmPassword", second)
                raw_submit(page, "form:has(#registerSubmit)")
                check(message in page.content(), f"Không thấy lỗi \"{message}\"")
            check(query("select count(*) from AspNetUsers where Email = ?", "sai.e2e@bookhaven.local")[0][0] == 0, "Vẫn tạo tài khoản")

        @case("FN-02", "BUY-01, NFR-06", "Đăng nhập sai 5 lần", "Báo sai chung chung, sau 5 lần bị khóa, nhập đúng vẫn bị chặn")
        def _(shots):
            page = login(browser, None)
            for number in range(6):
                page.goto(f"{BASE}/Identity/Account/Login")
                page.fill("#Input_Email", PENDING)
                page.fill("#Input_Password", PASSWORD if number == 5 else "Sai-mat-khau-1!")
                page.click("#login-submit")
                page.wait_for_load_state()
                if number == 0:
                    check("Email hoặc mật khẩu không đúng" in page.content(), "Thông báo sai khác mong đợi")
            check("/Lockout" in page.url, f"Không bị khóa: {page.url}")
            shots.append(shot(page, "fn-02-tai-khoan-tam-khoa"))

        @case("FN-03", "BUY-01", "Đăng nhập với returnUrl trỏ ra ngoài", "Không chuyển ra trang ngoài")
        def _(shots):
            page = login(browser, None)
            page.goto(f"{BASE}/Identity/Account/Login?returnUrl=https://example.com/")
            page.fill("#Input_Email", OTHER)
            page.fill("#Input_Password", PASSWORD)
            page.click("#login-submit")
            page.wait_for_load_state()
            check(page.url.startswith(BASE), page.url)

        @case("FN-04", "ADM-10, NFR-06", "Mở trang không thuộc vai trò mình", "Khách tới trang đăng nhập; sai vai trò tới trang không có quyền")
        def _(shots):
            for path in ("/Buyer/Orders", "/Seller", "/Admin", "/Admin/Payouts"):
                guest.goto(BASE + path)
                check("/Account/Login" in guest.url, f"Khách mở {path}: {guest.url}")
            shop = query("select min(Id) from Shops")[0][0]
            blocked = [(buyer, p) for p in ("/Seller", "/Seller/Finance", "/Admin", "/Admin/ProductApprovals", f"/Admin/SellerApprovals/Document/{shop}")]
            blocked += [(seller, p) for p in ("/Admin", "/Admin/Payouts", "/Admin/ProductApprovals", f"/Admin/SellerApprovals/Document/{shop}")] + [(admin, "/Buyer/Cart")]
            for page, path in blocked:
                page.goto(BASE + path)
                check("AccessDenied" in page.url, f"{path}: {page.url}")
            shots.append(shot(buyer, "fn-04-khong-co-quyen"))
            check(guest.goto(f"{BASE}/App_Data/ebooks/").status == 404, "Mở được /App_Data")

        @case("FN-05", "NFR-06", "Gửi form thiếu mã chống giả mạo", "Server trả 400, dữ liệu không đổi")
        def _(shots):
            answers = [page.request.post(BASE + path, form={"id": "1"}).status for page, path in ((buyer, "/Buyer/Cart/Add"), (seller, "/Seller/Finance/RequestPayout"), (admin, "/Admin/Payouts/Approve/1"))]
            check(answers == [400, 400, 400], f"Nhận {answers}")

        @case("FN-06", "BUY-09, BUY-08", "Sổ địa chỉ: thêm, đổi mặc định, sửa, chọn khi thanh toán, xóa", "Địa chỉ mặc định điền sẵn ở trang thanh toán, chọn địa chỉ khác thì đổi theo")
        def _(shots):
            fill_address(buyer, "Trần Thị Một", "1 Đường Mẫu")
            fill_address(buyer, "Trần Thị Hai", "2 Đường Mẫu")
            shots.append(shot(buyer, "fn-06-so-dia-chi"))
            add_to_cart(buyer, S.setdefault("sodo", book_url(buyer, "so do")), "Sách giấy")
            buyer.goto(f"{BASE}/Buyer/Checkout")
            default = query("select a.RecipientName from Addresses a join AspNetUsers u on u.Id = a.UserId where u.Email = ? and a.IsDefault = 1", OTHER)[0][0]
            check(buyer.input_value("#Form_RecipientName") == default, "Không điền sẵn địa chỉ mặc định")
            buyer.goto(f"{BASE}/Buyer/Addresses?fromCheckout=true")
            buyer.locator(".card, li, article", has_text="Trần Thị Hai").get_by_role("link", name="Giao đến địa chỉ này").first.click()
            buyer.wait_for_load_state()
            check(buyer.input_value("#Form_RecipientName") == "Trần Thị Hai", "Chọn địa chỉ khác mà không đổi")
            check("2 Đường Mẫu" in buyer.input_value("#Form_Address"), "Địa chỉ không đổi theo")
            buyer.goto(f"{BASE}/Buyer/Addresses")
            buyer.locator(".card, li, article", has_text="Trần Thị Hai").get_by_role("button", name="Đặt làm mặc định").first.click()
            buyer.wait_for_load_state()
            buyer.goto(f"{BASE}/Buyer/Checkout")
            check(buyer.input_value("#Form_RecipientName") == "Trần Thị Hai", "Đổi mặc định không có tác dụng")
            buyer.goto(f"{BASE}/Buyer/Addresses/Create")
            raw_submit(buyer, "form:has(#Form_Street)")
            check("/Addresses" in buyer.url and buyer.locator(".field-validation-error, .text-danger:not(:empty)").count() > 0, "Bỏ trống mà không báo lỗi")
            buyer.goto(f"{BASE}/Buyer/Addresses")
            before = buyer.get_by_role("button", name="Xóa").count()
            buyer.get_by_role("button", name="Xóa").last.click()
            buyer.wait_for_load_state()
            check(buyer.get_by_role("button", name="Xóa").count() == before - 1, "Chưa xóa địa chỉ")

        @case("FN-07", "BUY-07", "Bỏ chọn 1 món trong giỏ rồi thanh toán", "Chỉ tính món đã chọn; món bỏ chọn còn trong giỏ")
        def _(shots):
            add_to_cart(buyer, S.setdefault("clean", book_url(buyer, "clean code")), "Sách giấy")
            buyer.goto(f"{BASE}/Buyer/Cart")
            with buyer.expect_navigation():
                buyer.locator("input[name=selected]").first.uncheck()
            shots.append(shot(buyer, "fn-07-bo-chon-mot-mon"))
            checkout(buyer, "cod")
            S["cancel"] = orders(buyer, 1)[0]
            buyer.goto(f"{BASE}/Buyer/Cart")
            check(buyer.locator("input[name=selected]").count() == 1, "Món bỏ chọn không còn trong giỏ")

        @case("FN-08", "BUY-10, BR-01, BR-04", "Người mua hủy đơn Chờ xác nhận", "Đơn Đã hủy, kho được cộng lại; đơn Đang giao không có nút hủy")
        def _(shots):
            code, order_id = S["cancel"]
            stock = "select s.Stock from OrderItems i join Skus s on s.Id = i.SkuId where i.OrderId = ?"
            before = query(stock, order_id)[0][0]
            buyer.goto(f"{BASE}/Buyer/Orders/Details/{order_id}")
            buyer.locator("summary", has_text="Hủy đơn").click()
            buyer.fill("#reason", "Đổi ý")
            buyer.get_by_role("button", name="Xác nhận hủy đơn").click()
            buyer.wait_for_load_state()
            check(status(buyer, order_id) == "Đã hủy", "Đơn chưa hủy")
            shots.append(shot(buyer, "fn-08-huy-don", full=True))
            check(query(stock, order_id)[0][0] == before + 1, "Kho không được cộng lại")

        @case("FN-09", "BUY-08", "Sách giấy và ebook cùng một shop", "Tách 2 đơn con, đơn ebook không có phí vận chuyển")
        def _(shots):
            buyer.goto(f"{BASE}/Buyer/Cart")
            while buyer.get_by_role("button", name="Xóa").count():
                buyer.get_by_role("button", name="Xóa").first.click()
                buyer.wait_for_load_state()
            add_to_cart(buyer, S["sodo"], "Sách giấy")
            add_to_cart(buyer, S["sodo"], "Ebook")
            buyer.goto(f"{BASE}/Buyer/Checkout")
            expect(buyer.locator("main")).to_contain_text("Sẽ tạo 2 đơn con")
            shots.append(shot(buyer, "fn-09-tach-don-ebook", full=True))
            checkout(buyer, "vnpay")
            pay(buyer)
            new = orders(buyer, 2)
            S["mixed"] = {status(buyer, order_id): (code, order_id) for code, order_id in new}
            check(set(S["mixed"]) == {"Đã giao", "Chờ xác nhận"}, f"Trạng thái {list(S['mixed'])}")
            fees = [query("select ShippingFee from Orders where Id = ?", int(S["mixed"][k][1]))[0][0] for k in ("Đã giao", "Chờ xác nhận")]
            check(fees[0] == 0 and fees[1] > 0, f"Phí vận chuyển {fees}")

        @case("FN-10", "BR-18", "Gửi 12 yêu cầu tải ebook cùng lúc", "Chỉ 5 lần tải thành công")
        def _(shots):
            buyer.goto(f"{BASE}/Buyer/Library")
            buyer.locator("a[href*='/Library/Viewer/']").first.click()
            buyer.wait_for_load_state()
            token = buyer.locator("form[action*='/Library/Download/'] input[name=__RequestVerificationToken]").get_attribute("value")
            url = BASE + buyer.locator("form[action*='/Library/Download/']").get_attribute("action")
            cookies = "; ".join(f"{c['name']}={c['value']}" for c in buyer.context.cookies())
            body = urlencode({"__RequestVerificationToken": token}).encode()

            def download(_):
                try:
                    with urlopen(Request(url, body, {"Cookie": cookies}), timeout=30) as answer:
                        return "pdf" in answer.headers.get("Content-Type", "")
                except HTTPError as error:
                    return f"HTTP {error.code}"
            with ThreadPoolExecutor(12) as pool:
                got = list(pool.map(download, range(12)))
            check(got.count(True) == 5 and all(isinstance(g, bool) for g in got), f"Kết quả {got}")

        @case("FN-11", "BUY-13, BUY-08", "Thanh toán online thất bại", "Đơn Đã hủy, người mua có thông báo đơn bị hủy")
        def _(shots):
            add_to_cart(buyer, S["clean"], "Sách giấy")
            checkout(buyer, "vnpay")
            pay(buyer, "cancel")
            code, order_id = orders(buyer, 1)[0]
            check(status(buyer, order_id) == "Đã hủy", "Đơn chưa hủy")
            buyer.goto(f"{BASE}/Notifications")
            expect(buyer.locator("main")).to_contain_text(re.compile(re.escape(code) + ".*[Hh]ủy", re.S))
            shots.append(shot(buyer, "fn-11-thong-bao-huy"))

        @case("FN-12", "BUY-13", "Máy chủ email không chạy khi đặt hàng", "Đặt hàng vẫn thành công")
        def _(shots):
            nonlocal mailbox
            mailbox.stop()
            try:
                add_to_cart(buyer, S["clean"], "Sách giấy")
                checkout(buyer, "cod")
                S["late"] = orders(buyer, 1)[0]
                check(status(buyer, S["late"][1]) == "Chờ xác nhận", "Đơn không được tạo")
            finally:
                mailbox = start_mailbox()

        @case("FN-13", "SEL-01", "Nộp hồ sơ shop sai", "Báo đúng lỗi, không lưu hồ sơ")
        def _(shots):
            page = S["new"] = register(browser, NEW, "Lê Chủ Shop")
            page.click("#registerSubmit")
            page.wait_for_url(lambda url: "/Register" not in url)
            text, big = WORK / "van-ban.png", WORK / "anh-to.png"
            text.write_text("không phải ảnh", encoding="utf-8")
            big.write_bytes(Path(document).read_bytes() + b"\0" * (5 * 1024 * 1024 + 1))
            exe = WORK / "chuong-trinh.exe"
            exe.write_bytes(b"MZ")
            for options, label in ((dict(document=None), "thiếu ảnh"), (dict(document=str(exe)), "tệp exe"), (dict(document=str(text)), "tệp văn bản đổi đuôi"), (dict(document=str(big)), "ảnh trên 5 MB"),
                                   (dict(document=document, tax="123456789"), "mã số thuế 9 số"), (dict(document=document, account="12ab5678"), "số tài khoản có chữ"),
                                   (dict(document=document, name="Nhà sách Phương Nam"), "tên shop đã có")):
                fill_shop(page, **options)
                raw_submit(page, "form:has(#Form_TaxCode)")
                errors = page.locator(".text-danger, .alert-danger").filter(has_text=re.compile(r"\S")).count()
                check(errors > 0, f"Không báo lỗi khi {label}")
            shots.append(shot(page, "fn-13-ho-so-shop-sai", full=True))
            check(query("select count(*) from Shops s join AspNetUsers u on u.Id = s.OwnerId where u.Email = ?", NEW)[0][0] == 0, "Vẫn lưu hồ sơ")

        @case("FN-14", "SEL-01, ADM-01", "Từ chối hồ sơ, sửa gửi lại không chọn ảnh mới, hai Admin cùng xử lý", "Lý do quá ngắn bị chặn; gửi lại giữ ảnh cũ; Admin thứ hai bị báo hồ sơ đã xử lý")
        def _(shots):
            page = S["new"]
            fill_shop(page, document)
            page.get_by_role("button", name="Gửi hồ sơ").click()
            page.wait_for_load_state()
            open_seller_request(admin, "Shop Mới E2E")
            admin.fill("#rejectNote", "Sai")
            raw_submit(admin, "form:has(#rejectNote)")
            check("ít nhất 5 ký tự" in admin.content(), "Lý do ngắn vẫn được nhận")
            admin.fill("#rejectNote", "Mã số thuế không đúng")
            admin.locator("form:has(#rejectNote) button").first.click()
            admin.wait_for_load_state()
            page.goto(f"{BASE}/Buyer/ShopRegistration")
            expect(page.locator("main")).to_contain_text("Mã số thuế không đúng")
            shots.append(shot(page, "fn-14-bi-tu-choi"))
            page.fill("#Form_TaxCode", "9876543210")
            page.check("#Form_AgreeTerms")
            page.get_by_role("button", name="Gửi lại hồ sơ").click()
            page.wait_for_load_state()
            second = login(browser, ADMIN)
            open_seller_request(admin, "Shop Mới E2E")
            open_seller_request(second, "Shop Mới E2E")
            admin.get_by_role("button", name="Duyệt hồ sơ").click()
            admin.wait_for_load_state()
            second.get_by_role("button", name="Duyệt hồ sơ").click()
            second.wait_for_load_state()
            check("không còn ở trạng thái chờ duyệt" in second.content(), "Admin thứ hai không được báo")
            time.sleep(2.5)
            check(any(NEW in m["to"] for m in MAILS), "Chủ shop không nhận được email")

        @case("FN-15", "SEL-01, NFR-08", "Shop đã duyệt đổi số tài khoản nhận tiền", "Lưu được; Admin nhận thông báo chỉ có 4 số cuối")
        def _(shots):
            page = login(browser, NEW)
            page.goto(f"{BASE}/Seller/ShopProfile")
            page.fill("#Form_BankAccountNumber", "0000123987")
            page.get_by_role("button", name="Lưu thay đổi").click()
            page.wait_for_load_state()
            check(page.locator(".alert-success").count() > 0, "Không lưu được")
            admin.goto(f"{BASE}/Notifications")
            text = main_text(admin)
            check("3987" in text and "0000123987" not in text, "Thông báo cho Admin sai hoặc lộ số tài khoản")
            shots.append(shot(admin, "fn-15-admin-thong-bao"))
            expect_notice(page, "Tài khoản nhận tiền vừa được thay đổi")

        @case("FN-16", "ADM-03", "Thêm, sửa, xóa thể loại", "Thêm và sửa được; thể loại đang có sách không xóa được")
        def _(shots):
            def save(name, start):
                admin.goto(start)
                admin.fill("#Name", name)
                admin.get_by_role("button", name="Lưu thể loại").click()
                admin.wait_for_load_state()

            def delete(name):
                row = admin.locator("tbody tr").filter(has=admin.locator("th", has_text=re.compile(f"^{re.escape(name)}$"))).first
                row.locator("summary").click()
                row.get_by_role("button", name="Xác nhận xóa").click()
                admin.wait_for_load_state()
            save("Thể loại E2E", f"{BASE}/Admin/Categories/Edit")
            save("Thể loại E2E sửa", BASE + admin.get_by_role("link", name="Sửa Thể loại E2E").get_attribute("href"))
            expect(admin.locator("main")).to_contain_text("Thể loại E2E sửa")
            delete("Tiểu thuyết")
            check("Không thể xóa" in alert(admin), alert(admin))
            shots.append(shot(admin, "fn-16-khong-xoa-duoc-the-loai"))
            delete("Thể loại E2E sửa")
            check("Thể loại E2E" not in admin.locator("tbody").inner_text(), "Chưa xóa")

        @case("FN-17", "ADM-06, BR-10", "Cấu hình phí 6,5% / 2,5% / thể loại 7,25%", "Lưu đúng số lẻ, đơn cũ giữ mức cũ; 60% bị từ chối")
        def _(shots):
            old = query("select CommissionAmount, PaymentFeeAmount from Orders where Id = ?", int(S["mixed"]["Chờ xác nhận"][1]))
            admin.goto(f"{BASE}/Admin/Fees")
            admin.fill("#Form_DefaultCommissionPercent", "6.5")
            admin.fill("#Form_PaymentFeePercent", "2.5")
            admin.get_by_label("Tiểu thuyết", exact=True).fill("7.25")
            admin.get_by_role("button", name="Lưu cấu hình phí").click()
            admin.wait_for_load_state()
            admin.goto(f"{BASE}/Admin/Fees")
            shown = [admin.input_value(s) for s in ("#Form_DefaultCommissionPercent", "#Form_PaymentFeePercent")] + [admin.get_by_label("Tiểu thuyết", exact=True).input_value()]
            check([float(v) for v in shown] == [6.5, 2.5, 7.25], f"Lưu thành {shown}")
            shots.append(shot(admin, "fn-17-cau-hinh-phi", full=True))
            check(query("select CommissionAmount, PaymentFeeAmount from Orders where Id = ?", int(S["mixed"]["Chờ xác nhận"][1])) == old, "Đơn cũ bị đổi phí")
            admin.fill("#Form_DefaultCommissionPercent", "60")
            raw_submit(admin, "form:has(#Form_PaymentFeePercent)")
            check(admin.locator(".text-danger").filter(has_text=re.compile(r"\S")).count() > 0, "60% vẫn được nhận")

        @case("FN-18", "ADM-04", "Lọc đơn toàn sàn theo trạng thái và COD", "Chỉ ra đơn khớp")
        def _(shots):
            admin.goto(f"{BASE}/Admin/Orders?q={OTHER}&method=Cod&status=Cancelled")
            rows = admin.locator("tbody tr")
            texts = [rows.nth(i).inner_text() for i in range(rows.count())]
            check(texts and all("COD" in t and "Đã hủy" in t and OTHER in t for t in texts), f"{len(texts)} dòng không khớp")
            shots.append(shot(admin, "fn-18-loc-don-toan-san"))

        @case("FN-19", "ADM-09, BUY-02", "Sách nổi bật và trang chính sách", "Bỏ/đặt nổi bật đổi trang chủ; thẻ HTML hiện dạng chữ, không chạy")
        def _(shots):
            admin.goto(f"{BASE}/Admin/Content/Featured")
            row = admin.locator("tbody tr").filter(has=admin.get_by_role("button", name="Đặt nổi bật")).first
            title = row.locator("th, td").first.inner_text().strip().splitlines()[0]
            row.locator("input[name=sortOrder]").first.fill("-5")
            row.get_by_role("button", name="Đặt nổi bật").click()
            admin.wait_for_load_state()
            shots.append(shot(admin, "fn-19-sach-noi-bat"))
            guest.goto(BASE)
            expect(guest.locator("main")).to_contain_text(title)
            check(guest.get_by_role("link", name="Đăng nhập").count() > 0, "Khách không thấy nút Đăng nhập")
            admin.goto(f"{BASE}/Admin/Content/EditPage")
            admin.fill("#Slug", "trang-e2e")
            admin.fill("#Title", "Trang thử nghiệm")
            admin.fill("#Content", "<script>window.hacked = 1</script><b>đậm</b>")
            admin.get_by_role("button", name="Lưu").click()
            admin.wait_for_load_state()
            page = guest
            page.goto(BASE + admin.locator("a[href*='trang-e2e']", has_text="Xem").get_attribute("href"))
            check("<b>đậm</b>" in main_text(page) and page.evaluate("window.hacked") is None, "HTML bị thực thi")
            shots.append(shot(page, "fn-19-trang-chinh-sach"))

        @case("FN-20", "BUY-06", "Trang shop", "Hiện tên shop và sách của shop; shop không tồn tại trả 404")
        def _(shots):
            guest.goto(BASE + S["sodo"])
            link = guest.locator("a[href*='sellerId=']").first.get_attribute("href")
            guest.goto(BASE + link)
            expect(guest.locator("main")).to_contain_text("Nhà sách Phương Nam")
            for bad in ("khong-co", query("select Id from AspNetUsers where Email = ?", OTHER)[0][0]):
                check(guest.goto(f"{BASE}/Buyer/Shop?sellerId={bad}").status == 404, f"sellerId={bad} không trả 404")

        @case("FN-21", "BUY-05", "Trang sản phẩm", "Sai tên trong địa chỉ thì chuyển 301 về đúng; đủ thông tin; phiên bản hết hàng bị khóa")
        def _(shots):
            product = re.search(r"-(\d+)$", S["sodo"]).group(1)
            answer = guest.request.get(f"{BASE}/sach/sai-ten-{product}", max_redirects=0)
            check(answer.status == 301 and answer.headers["location"].endswith(S["sodo"]), f"{answer.status} {answer.headers.get('location')}")
            guest.goto(BASE + S["sodo"])
            for part in ("Tác giả", "Thể loại", "Sách giấy", "Ebook", "Còn ", "Phí ship", "Nhà sách Phương Nam"):
                check(part in main_text(guest), f"Thiếu \"{part}\"")
            seller.goto(f"{BASE}/Seller/Products/Edit/{product}")
            form = paper_row(seller)
            stock = seller.locator(f"#{form}-stock").input_value()
            for value in ("0", stock):
                seller.fill(f"#{form}-stock", value)
                seller.locator(f"#{form} button").click()
                seller.wait_for_load_state()
                if value == "0":
                    guest.goto(BASE + S["sodo"])
                    sku = guest.locator("label.bh-sku", has_text="Hết hàng")
                    check(sku.count() == 1 and sku.locator("input").is_disabled(), "Phiên bản hết hàng vẫn chọn được")
                    shots.append(shot(guest, "fn-21-het-hang"))

        @case("FN-22", "SEL-02", "Đổi định dạng phiên bản đã có đơn; xóa phiên bản cuối của sách đang bán", "Bị từ chối, báo đúng lý do")
        def _(shots):
            product = re.search(r"-(\d+)$", S["sodo"]).group(1)
            seller.goto(f"{BASE}/Seller/Products/Edit/{product}")
            form = paper_row(seller)
            seller.select_option(f"#{form}-format", "Ebook")
            seller.locator(f"#{form} button").click()
            seller.wait_for_load_state()
            message = seller.locator(".alert-danger").first.inner_text().strip()
            shots.append(shot(seller, "fn-22-khong-doi-dinh-dang"))
            check(query("select count(*) from Skus where ProductId = ? and Format = 'Physical'", int(product))[0][0] == 1, "Định dạng đã bị đổi")
            email, single = query("select min(u.Email), min(p.Id) from Products p join AspNetUsers u on u.Id = p.SellerId where p.IsPublished = 1 and p.ModerationStatus = 'Approved'"
                                  " and (select count(*) from Skus s where s.ProductId = p.Id) = 1 and not exists (select 1 from OrderItems i where i.ProductId = p.Id) group by p.Id order by p.Id")[0]
            page = login(browser, email)
            page.goto(f"{BASE}/Seller/Products/Edit/{single}")
            page.locator("form[action*='DeleteSku'] button").click()
            page.wait_for_load_state()
            last = page.locator(".alert-danger").first.inner_text().strip()
            check("phiên bản cuối" in last, last)
            return f"{message} {last}"

        @case("FN-23", "ADM-02, BUY-13", "Admin duyệt sách chờ duyệt", "Seller nhận thông báo web và email kết quả")
        def _(shots):
            admin.goto(f"{BASE}/Admin/ProductApprovals")
            shots.append(shot(admin, "fn-23-sach-cho-duyet"))
            count = len(MAILS)
            admin.locator("a[href*='/ProductApprovals/Details/']").first.click()
            admin.wait_for_load_state()
            admin.fill("#rejectNote", "Ảnh bìa không rõ")
            admin.get_by_role("button", name="Từ chối sách").click()
            admin.wait_for_load_state()
            time.sleep(2.5)
            check(any(SHOP_TEST in m["to"] for m in MAILS[count:]), "Seller không nhận được email")
            page = login(browser, SHOP_TEST)
            page.goto(f"{BASE}/Notifications")
            expect(page.locator("main")).to_contain_text("Ảnh bìa không rõ")
            shots.append(shot(page, "fn-23-seller-nhan-thong-bao"))

        @case("FN-24", "BUY-04", "Lọc theo thể loại, định dạng, khoảng giá và sắp xếp", "Kết quả đúng điều kiện, giá tăng dần")
        def _(shots):
            guest.goto(f"{BASE}/Buyer/Catalog")
            guest.select_option("main select[name=format]", label="Ebook")
            guest.fill("main input[name=minPrice]", "30000")
            guest.fill("main input[name=maxPrice]", "80000")
            guest.locator("main select[name=sort]").select_option("PriceAsc")
            guest.get_by_role("button", name="Lọc kết quả").click()
            guest.wait_for_load_state()
            shots.append(shot(guest, "fn-24-loc-sap-xep"))
            cards = guest.locator("main article, main .bh-book-card")
            texts = [cards.nth(i).inner_text() for i in range(cards.count())]
            check(texts and all("Ebook" in t for t in texts), "Có sách không có ebook")
            prices = [int(re.search(r"([\d.]+)\s*₫", t).group(1).replace(".", "")) for t in texts]
            check(prices == sorted(prices), f"Giá không tăng dần: {prices}")
            return f"{len(texts)} sách ở trang đầu, giá từ {prices[0]:,} tới {prices[-1]:,} ₫".replace(",", ".")

        @case("FN-25", "ADM-07, SEL-06", "Admin từ chối yêu cầu rút tiền", "Thiếu lý do thì bị chặn; có lý do thì Từ chối, số dư không đổi, không ghi sổ")
        def _(shots):
            order_id = S["late"][1]
            seller_step(seller, order_id, "Xác nhận & sinh mã vận đơn")
            seller_step(seller, order_id, "đã giao")
            seller.goto(f"{BASE}/Seller/Finance")
            time.sleep(1.5)
            run_job(admin, "completion")
            check(status(buyer, order_id) == "Hoàn tất", "Đơn chưa hoàn tất")
            money = balance(seller)
            seller.fill("#PayoutForm_Amount", "50000")
            seller.fill("#PayoutForm_BankAccountInfo", "Ngân hàng Mẫu - 0000123456 - NHA SACH MAU")
            seller.get_by_role("button", name="Gửi yêu cầu").click()
            seller.wait_for_load_state()
            admin.goto(f"{BASE}/Admin/Payouts?status=Pending")
            raw_submit(admin, "form[action*='/Payouts/Reject/']")
            check(admin.locator(".alert-danger").count() > 0, "Thiếu lý do vẫn từ chối được")
            admin.goto(f"{BASE}/Admin/Payouts?status=Pending")
            admin.locator("input[name=reason]").first.fill("Số tài khoản không khớp hồ sơ")
            admin.locator("form[action*='/Payouts/Reject/'] button").first.click()
            admin.wait_for_load_state()
            check(balance(seller) == money, "Số dư bị đổi")
            expect(seller.locator("main")).to_contain_text("Số tài khoản không khớp hồ sơ")
            shots.append(shot(seller, "fn-25-bi-tu-choi-rut-tien", full=True))
            check(query("select count(*) from LedgerEntries where Type = 'Payout'")[0][0] == 0, "Vẫn ghi sổ")
    finally:
        ok = save_results("ket-qua-chuc-nang.json")
        browser.close()
        playwright.stop()
        app.stop()
        mailbox.stop()
    return ok


if __name__ == "__main__":
    SHOTS.mkdir(parents=True, exist_ok=True)
    WORK.mkdir(parents=True, exist_ok=True)
    if Path(WORK / "e2e.db").exists() and not SQL_CONNECTION:
        sys.exit(f"{WORK / 'e2e.db'} đã có. Dùng thư mục E2E_WORK_DIR mới.")
    sys.exit(0 if main() else 1)
