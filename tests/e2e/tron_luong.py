"""P5-08: test trọn luồng trên giao diện thật. Cách chạy: xem README.md cùng thư mục."""
import os
import re
import sys
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

from harness import (BASE, MAILS, PAGES, PASSWORD, SHOTS, SQL_CONNECTION, WORK, App, age_delivery, case, make_image, query, save_results, shot, start_mailbox)

ADMIN, SELLER, SELLER_2, BUYER, OTHER = ("admin@bookhaven.local", "nguoiban.e2e@bookhaven.local", "nhasach.phuongnam@bookhaven.local",
                                         "nguoimua.e2e@bookhaven.local", "buyer.test@bookhaven.local")
PAPER, EBOOK = "Chuyện phố cũ (E2E)", "Sổ tay học C# (E2E)"
PDF = str(Path(__file__).parents[2] / "src/BookHaven.Web/Data/SeedFiles/ebook-mau.pdf")
S = {}  # mã đơn, địa chỉ trang dùng lại giữa các ca


def check(condition, message):
    if not condition:
        raise AssertionError(message)


def alert(page):
    return page.locator(".alert").first.inner_text().strip()


def login(browser, email, width=1366):
    context = browser.new_context(viewport={"width": width, "height": 850}, locale="vi-VN", accept_downloads=True)
    context.set_default_timeout(10_000)
    page = context.new_page()
    PAGES.append(page)
    page.on("dialog", lambda dialog: dialog.accept())
    if email:
        page.goto(f"{BASE}/Identity/Account/Login")
        page.fill("#Input_Email", email)
        page.fill("#Input_Password", PASSWORD)
        page.click("#login-submit")
        page.wait_for_url(lambda url: "/Account/Login" not in url)
    return page


def register(browser, email, name):
    page = login(browser, None)
    page.goto(f"{BASE}/Identity/Account/Register")
    page.fill("#Input_FullName", name)
    page.fill("#Input_Email", email)
    page.fill("#Input_Password", PASSWORD)
    page.fill("#Input_ConfirmPassword", PASSWORD)
    page.check("#Input_AgreeTerms")
    return page


def book_url(page, title):
    page.goto(f"{BASE}/Buyer/Catalog?q={title}")
    return page.locator("a[href^='/sach/']").first.get_attribute("href")


def add_to_cart(page, url, label, quantity=1):
    page.goto(BASE + url)
    page.locator("label.bh-sku", has_text=label).click()
    page.fill("#bh-qty-input", str(quantity))
    page.get_by_role("button", name="Thêm vào giỏ").click()
    page.wait_for_load_state()


def checkout(page, method):
    page.goto(f"{BASE}/Buyer/Checkout")
    if page.locator("[name='Form.RecipientName']:visible").count():
        page.fill("[name='Form.RecipientName']", "Trần Thị Mua")
        page.fill("[name='Form.Phone']", "0900000001")
        page.fill("[name='Form.Address']", "1 Đường Mẫu, Phường Mẫu, TP. Hồ Chí Minh")
    page.check(f"#pm-{method}")
    page.get_by_role("button", name="Đặt hàng").click()
    page.wait_for_load_state()


def pay(page, outcome="success"):
    page.locator(f"button[name=outcome][value={outcome}]").click()
    page.wait_for_load_state()


def orders(page, count):
    """Mã và id các đơn con mới nhất của người mua."""
    page.goto(f"{BASE}/Buyer/Orders")
    links = page.locator("a.fw-semibold[href*='/Buyer/Orders/Details/']")
    return [(links.nth(i).inner_text().strip(), links.nth(i).get_attribute("href").rsplit("/", 1)[1]) for i in range(count)]


def status(page, order_id):
    page.goto(f"{BASE}/Buyer/Orders/Details/{order_id}")
    return page.locator("main .badge").first.inner_text().strip()


def expect_notice(page, text):
    page.goto(f"{BASE}/Notifications")
    expect(page.locator("main")).to_contain_text(text)


def seller_step(page, order_id, button):
    page.goto(f"{BASE}/Seller/Orders/Details/{order_id}")
    page.get_by_role("button", name=button).click()
    page.wait_for_load_state()


def run_job(page, job):
    page.goto(f"{BASE}/Admin/Jobs")
    page.locator(f"form:has(input[value='{job}']) button").click()
    page.wait_for_load_state()


def money(text):
    return int(re.sub(r"[^\d]", "", text) or 0)


def balance(page):
    page.goto(f"{BASE}/Seller/Finance")
    text = page.locator("main").inner_text()
    return money(re.search(r"khả dụng\s*\n?\s*([\d.]+)\s*₫", text, re.I).group(1))


def main():
    app, mailbox = App(), start_mailbox()
    cover = make_image("bia.png", "CHUYỆN\nPHỐ CŨ")
    cover_2 = make_image("bia-ebook.png", "SỔ TAY\nHỌC C#", color="#2f4858")
    paper_doc = make_image("giay-to.png", "GIẤY TỜ MẪU\nDữ liệu giả", (900, 560), "#555555")
    evidence = make_image("bang-chung.png", "ẢNH SÁCH RÁCH\n(mẫu)", (800, 600), "#6b3030")
    playwright = sync_playwright().start()
    browser = playwright.chromium.launch(channel=os.environ.get("E2E_BROWSER", "chrome"), args=["--lang=vi"])
    try:
        if SQL_CONNECTION:
            app.seed_sql_server()
        app.start(ReturnWindow="00:30:00")
        admin = login(browser, ADMIN)

        # ---------- 1. Đăng ký, hồ sơ shop, duyệt seller ----------
        @case("E2E-01", "BUY-01", "Đăng ký tài khoản người mua và người bán", "Đăng ký xong vào web ngay; chưa đồng ý điều khoản thì bị chặn")
        def _(shots):
            page = register(browser, BUYER, "Trần Thị Mua")
            shots.append(shot(page, "01-dang-ky"))
            page.uncheck("#Input_AgreeTerms")
            page.click("#registerSubmit")
            check("/Register" in page.url, "Chưa đồng ý điều khoản mà vẫn đăng ký được")
            for field in ("#Input_Password", "#Input_ConfirmPassword"):
                page.fill(field, PASSWORD)
            page.check("#Input_AgreeTerms")
            page.click("#registerSubmit")
            page.wait_for_url(lambda url: "/Register" not in url)
            S["buyer"] = page
            page = register(browser, SELLER, "Nguyễn Văn Bán")
            page.click("#registerSubmit")
            page.wait_for_url(lambda url: "/Register" not in url)
            S["seller"] = page

        @case("E2E-02", "SEL-01", "Nộp hồ sơ shop", "Hồ sơ ở trạng thái Chờ duyệt, chưa vào được Seller Center")
        def _(shots):
            page = S["seller"]
            page.goto(f"{BASE}/Buyer/ShopRegistration")
            page.fill("#Form_Name", "Nhà sách Phố Cũ")
            page.fill("#Form_TaxCode", "0123456789")
            page.set_input_files("#Form_Document", paper_doc)
            page.fill("#Form_BankName", "Ngân hàng Mẫu")
            page.fill("#Form_BankAccountNumber", "0000123456")
            page.fill("#Form_BankAccountHolder", "NGUYEN VAN BAN")
            page.check("#Form_AgreeTerms")
            shots.append(shot(page, "02-ho-so-shop", full=True))
            page.get_by_role("button", name="Gửi hồ sơ").click()
            page.wait_for_load_state()
            expect(page.locator("main")).to_contain_text("Chờ duyệt")
            check(page.locator("#Form_Name").count() == 0, "Hồ sơ đang chờ duyệt mà vẫn hiện form gửi")
            expect_notice(admin, "Nhà sách Phố Cũ")
            page.goto(f"{BASE}/Seller")
            check("AccessDenied" in page.url, f"Chưa duyệt mà mở được Seller Center: {page.url}")

        @case("E2E-03", "ADM-01", "Admin yêu cầu bổ sung, seller nộp lại, Admin duyệt", "Seller thấy ghi chú, nộp lại được; duyệt xong vào được Seller Center")
        def _(shots):
            def open_details():
                admin.goto(f"{BASE}/Admin/SellerApprovals?all=true")
                admin.locator("tbody tr", has_text="Nhà sách Phố Cũ").locator("a[href*='/SellerApprovals/Details/']").first.click()
                admin.wait_for_load_state()
            open_details()
            shots.append(shot(admin, "03-admin-duyet-seller", full=True))
            admin.fill("#moreInfoNote", "Ảnh giấy tờ bị mờ, vui lòng tải lại")
            admin.get_by_role("button", name="Gửi yêu cầu bổ sung").click()
            admin.wait_for_load_state()
            page = S["seller"]
            page.goto(f"{BASE}/Buyer/ShopRegistration")
            expect(page.locator("main")).to_contain_text("Ảnh giấy tờ bị mờ")
            page.set_input_files("#Form_Document", paper_doc)
            page.check("#Form_AgreeTerms")
            page.get_by_role("button", name="Gửi lại hồ sơ").click()
            page.wait_for_load_state()
            open_details()
            admin.get_by_role("button", name="Duyệt hồ sơ").click()
            admin.wait_for_load_state()
            page.goto(f"{BASE}/Buyer/ShopRegistration")   # quyền Seller có ngay, không phải đăng nhập lại
            check(page.url.rstrip("/").endswith("/Seller"), page.url)
            shots.append(shot(page, "03-seller-center"))

        # ---------- 2. Đăng sách, duyệt sách ----------
        @case("E2E-04", "SEL-02", "Seller đăng sách giấy", "Sách ở trạng thái Chờ duyệt, người mua chưa thấy")
        def _(shots):
            page = S["seller"]
            page.goto(f"{BASE}/Seller/Products/Create")
            page.fill("#Form_Title", PAPER)
            page.select_option("#Form_CategoryId", index=1)
            page.locator("[name$='.Author']").fill("Tác giả Mẫu")
            page.locator("[name$='.Publisher']").fill("NXB Mẫu")
            page.locator("[name$='.PublishYear']").fill("2024")
            page.locator("[name$='.PageCount']").fill("240")
            page.locator("[name$='.Description']").fill("Sách mẫu dùng để kiểm thử trọn luồng.")
            page.check("#Form_IsPublished")
            page.set_input_files("#coverFile", cover)
            page.check("#Form_IncludePhysical")
            page.fill("#Form_PhysicalSkuName", "Bìa mềm")
            page.fill("#Form_PhysicalPrice", "100000")
            page.fill("#Form_PhysicalStock", "4")
            page.uncheck("#Form_IncludeEbook")
            shots.append(shot(page, "04-dang-sach", full=True))
            page.get_by_role("button", name="Lưu & tạo sách").click()
            page.wait_for_load_state()
            S["buyer"].goto(f"{BASE}/Buyer/Catalog?q=chuyen pho cu")
            expect(S["buyer"].locator("main")).to_contain_text("Không tìm thấy sách phù hợp")
            expect_notice(admin, PAPER)

        @case("E2E-05", "SEL-11", "Seller đăng ebook, tải PDF và giấy tờ", "Tệp giả PDF bị từ chối; tệp đúng được lưu, sách chờ duyệt")
        def _(shots):
            page = S["seller"]
            page.goto(f"{BASE}/Seller/Products/Create")
            page.fill("#Form_Title", EBOOK)
            page.select_option("#Form_CategoryId", index=1)
            page.locator("[name$='.Author']").fill("Tác giả Mẫu")
            page.check("#Form_IsPublished")
            page.set_input_files("#coverFile", cover_2)
            page.uncheck("#Form_IncludePhysical")
            page.check("#Form_IncludeEbook")
            page.fill("#Form_EbookSkuName", "Ebook PDF")
            page.fill("#Form_EbookPrice", "60000")
            page.get_by_role("button", name="Lưu & tạo sách").click()
            page.wait_for_load_state()
            if "/Edit/" not in page.url:
                page.locator("a.fw-semibold", has_text=EBOOK).click()
                page.wait_for_load_state()
            fake = WORK / "gia-mao.pdf"
            fake.write_bytes(b"MZ khong phai PDF")
            page.set_input_files("input[name=pdfFile]", str(fake))
            page.set_input_files("input[name=licenseFile]", paper_doc)
            page.get_by_role("button", name="Tải tệp lên").click()
            page.wait_for_load_state()
            rejected = page.locator(".alert-danger").first.inner_text().strip()
            page.set_input_files("input[name=pdfFile]", PDF)
            page.set_input_files("input[name=licenseFile]", paper_doc)
            page.get_by_role("button", name="Tải tệp lên").click()
            page.wait_for_load_state()
            expect(page.get_by_role("button", name="Cập nhật tệp")).to_be_visible()
            shots.append(shot(page, "05-tai-tep-ebook", full=True))
            return f"Tệp giả: \"{rejected}\". Tệp thật đã lưu."

        @case("E2E-06", "ADM-02", "Admin từ chối, seller sửa, Admin duyệt cả 2 sách", "Seller thấy lý do; duyệt xong sách hiện ngay khi tìm không dấu")
        def _(shots):
            def open_details(title):
                admin.goto(f"{BASE}/Admin/ProductApprovals?all=true")
                admin.locator("tr", has_text=title).locator("a[href*='/ProductApprovals/Details/']").first.click()
                admin.wait_for_load_state()
            open_details(PAPER)
            admin.fill("#rejectNote", "Mô tả quá ngắn")
            admin.get_by_role("button", name="Từ chối sách").click()
            admin.wait_for_load_state()
            page = S["seller"]
            page.goto(f"{BASE}/Seller/Products")
            page.locator("a.fw-semibold", has_text=PAPER).click()
            expect(page.locator("main")).to_contain_text("Mô tả quá ngắn")
            shots.append(shot(page, "06-seller-thay-ly-do"))
            page.locator("[name$='.Description']").fill("Sách mẫu dùng để kiểm thử trọn luồng, đã bổ sung mô tả.")
            page.get_by_role("button", name="Lưu thay đổi").click()
            page.wait_for_load_state()
            for title in (PAPER, EBOOK):
                open_details(title)
                if title == EBOOK:
                    shots.append(shot(admin, "06-admin-duyet-ebook", full=True))
                admin.get_by_role("button", name="Duyệt", exact=False).first.click()
                admin.wait_for_load_state()
            buyer = S["buyer"]
            S["paper"], S["ebook"] = book_url(buyer, "chuyen pho cu"), book_url(buyer, "so tay hoc c#".replace("#", "%23"))
            buyer.goto(BASE + S["paper"])
            text = buyer.locator("main").inner_text()
            for part in ("Tác giả Mẫu", "NXB Mẫu", "2024", "240", "100.000", "Còn 4 cuốn", "Phí ship", "Nhà sách Phố Cũ"):
                check(part in text, f"Trang sách thiếu \"{part}\"")
            shots.append(shot(buyer, "06-chi-tiet-sach"))

        # ---------- 3. Mua hàng ----------
        @case("E2E-07", "BUY-07, BUY-08, BUY-13", "Đặt hàng COD từ 2 shop", "1 đơn tổng, 2 đơn con Chờ xác nhận, phí ship từng shop, có email xác nhận")
        def _(shots):
            page = S["buyer"]
            page.goto(f"{BASE}/Buyer/Shop?sellerId=" + S.setdefault("seller2", seller_id(page, "so do")))
            add_to_cart(page, S["paper"], "Bìa mềm", 2)
            add_to_cart(page, book_url(page, "so do"), "Sách giấy", 1)
            page.goto(f"{BASE}/Buyer/Cart")
            shots.append(shot(page, "07-gio-hang-2-shop"))
            page.goto(f"{BASE}/Buyer/Checkout")
            shots.append(shot(page, "07-thanh-toan", full=True))
            checkout(page, "cod")
            shots.append(shot(page, "07-dat-hang-xong", full=True))
            text = page.locator("main").inner_text()
            check("Nhà sách Phố Cũ" in text and SELLER not in text, "Trang Đơn mua hiện email người bán thay cho tên shop")
            new = orders(page, 2)
            S["cod"] = {}
            for code, order_id in new:
                check(status(page, order_id) == "Chờ xác nhận", f"Đơn {code} không ở Chờ xác nhận")
                S["cod"]["mine" if PAPER in page.locator("main").inner_text() else "other"] = (code, order_id)
            check(len(S["cod"]) == 2, "Không tách thành 2 đơn con theo shop")
            page.wait_for_timeout(2500)
            mails = [m for m in MAILS if BUYER in m["to"]]
            check(mails, "Không nhận được email xác nhận đơn")
            S["mail"] = mails[-1]
            view = browser.new_page(viewport={"width": 760, "height": 900})
            view.set_content(mails[-1]["html"])
            shots.append(shot(view, "07-email-xac-nhan", full=True))
            view.close()
            return f"2 đơn con {new[0][0]}, {new[1][0]}; email \"{mails[-1]['subject']}\""

        @case("E2E-08", "BR-16", "Giỏ có ebook, chọn COD", "COD bị khóa, chỉ cho thanh toán online")
        def _(shots):
            page = S["buyer"]
            add_to_cart(page, S["ebook"], "Ebook")
            page.goto(f"{BASE}/Buyer/Checkout")
            expect(page.locator("#pm-cod")).to_be_disabled()
            shots.append(shot(page, "08-cod-bi-khoa-voi-ebook", full=True))

        @case("E2E-09", "BUY-08", "Hủy ở trang thanh toán", "Đơn Đã hủy, không có ebook trong Tủ ebook")
        def _(shots):
            page = S["buyer"]
            checkout(page, "vnpay")
            shots.append(shot(page, "09-vnpay-gia-lap"))
            pay(page, "cancel")
            code, order_id = orders(page, 1)[0]
            check(status(page, order_id) == "Đã hủy", f"Đơn {code} chưa hủy")
            page.goto(f"{BASE}/Buyer/Library")
            check(EBOOK not in page.locator("main").inner_text(), "Chưa trả tiền mà đã có ebook")

        @case("E2E-10", "BUY-18, BR-16", "Mua ebook, thanh toán thành công", "Đơn Đã giao ngay, ebook có trong Tủ ebook, đọc được")
        def _(shots):
            page = S["buyer"]
            add_to_cart(page, S["ebook"], "Ebook")
            checkout(page, "vnpay")
            pay(page)
            shots.append(shot(page, "10-thanh-toan-thanh-cong"))
            S["ebook_order"] = orders(page, 1)[0]
            check(status(page, S["ebook_order"][1]) == "Đã giao", "Đơn ebook không chuyển Đã giao")
            page.goto(f"{BASE}/Buyer/Library")
            expect(page.locator("main")).to_contain_text(EBOOK)
            shots.append(shot(page, "10-tu-ebook"))
            S["viewer"] = page.locator("a[href*='/Library/Viewer/']").first.get_attribute("href")
            page.goto(BASE + S["viewer"])
            page.wait_for_timeout(2000)   # chờ trình xem PDF của trình duyệt
            shots.append(shot(page, "10-doc-ebook"))
            response = page.request.get(BASE + S["viewer"].replace("Viewer", "File"))
            check(response.status == 200 and response.body().startswith(b"%PDF-"), f"Không đọc được PDF: {response.status}")

        @case("E2E-11", "BR-18", "Tải ebook 6 lần; người khác mở link", "5 lần đầu tải được, lần 6 bị chặn nhưng vẫn đọc được; người chưa mua bị chặn")
        def _(shots):
            page = S["buyer"]
            page.goto(BASE + S["viewer"])
            token = page.locator("form[action*='/Library/Download/'] input[name=__RequestVerificationToken]").get_attribute("value")
            url = BASE + S["viewer"].replace("Viewer", "Download")
            types = [page.request.post(url, form={"__RequestVerificationToken": token}).headers.get("content-type", "") for _ in range(6)]
            check(all("pdf" in t for t in types[:5]) and "pdf" not in types[5], f"Kết quả 6 lần tải: {types}")
            page.goto(f"{BASE}/Buyer/Library")
            shots.append(shot(page, "11-het-luot-tai"))
            check(page.request.get(BASE + S["viewer"].replace("Viewer", "File")).status == 200, "Hết lượt tải thì không đọc được nữa")
            other = S["other"] = login(browser, OTHER)
            code = other.goto(BASE + S["viewer"].replace("Viewer", "File")).status
            check(code == 404, f"Người chưa mua nhận mã {code}")

        @case("E2E-12", "BR-05", "Mua quá tồn kho", "Bị chặn, báo số còn lại")
        def _(shots):
            page = S["other"]
            add_to_cart(page, S["paper"], "Bìa mềm", 3)   # còn 2 sau đơn COD
            message = page.locator(".alert-danger").first.inner_text().strip()
            shots.append(shot(page, "12-qua-ton-kho"))
            check("2" in message, message)
            return message

        # ---------- 4. Giao hàng, đánh giá ----------
        @case("E2E-13", "SEL-04", "Seller xác nhận đơn rồi cập nhật đã giao", "Có mã vận đơn, đơn Đang giao rồi Đã giao; shop khác không mở được đơn")
        def _(shots):
            seller, (code, order_id) = S["seller"], S["cod"]["mine"]
            other_id = S["cod"]["other"][1]
            check(seller.goto(f"{BASE}/Seller/Orders/Details/{other_id}").status == 404, "Mở được đơn của shop khác")
            seller_step(seller, order_id, "Xác nhận & sinh mã vận đơn")
            seller.goto(f"{BASE}/Seller/Orders/Details/{order_id}")
            shots.append(shot(seller, "13-seller-xac-nhan-don", full=True))
            check(status(S["buyer"], order_id) == "Đang giao", "Đơn chưa sang Đang giao")
            seller.get_by_role("button", name="đã giao").click()
            seller.wait_for_load_state()
            check(status(S["buyer"], order_id) == "Đã giao", "Đơn chưa sang Đã giao")
            shots.append(shot(S["buyer"], "13-don-da-giao", full=True))
            second = S["seller2_page"] = login(browser, SELLER_2)
            seller_step(second, other_id, "Xác nhận & sinh mã vận đơn")
            seller_step(second, other_id, "đã giao")

        @case("E2E-14", "BUY-12, BR-13", "Người mua đánh giá sách đã nhận", "Đánh giá hiện ở trang sách, không đánh giá được lần 2 cho cùng đơn")
        def _(shots):
            page, order_id = S["buyer"], S["cod"]["mine"][1]
            page.goto(f"{BASE}/Buyer/Reviews")
            link = page.locator(f"a[href*='/Reviews/Create'][href*='orderId={order_id}']").first.get_attribute("href")
            page.goto(BASE + link)
            page.locator("label[for=star4]").click()
            page.fill("#Comment", "Sách đẹp, giao nhanh.")
            shots.append(shot(page, "14-viet-danh-gia"))
            page.get_by_role("button", name="Gửi đánh giá").click()
            page.wait_for_load_state()
            page.goto(BASE + S["paper"])
            expect(page.locator("main")).to_contain_text("Sách đẹp, giao nhanh.")
            page.goto(f"{BASE}/Buyer/Reviews")
            check(page.locator(f"a[href*='orderId={order_id}']").count() == 0, "Vẫn mời đánh giá lại")

        # ---------- 5. Đổi trả ----------
        def request_return(order_id, reason):
            page = S["buyer"]
            page.goto(f"{BASE}/Buyer/Returns/Create?orderId={order_id}")
            page.fill("#reason", reason)
            page.set_input_files("#evidenceFiles", evidence)
            page.get_by_role("button", name="Gửi yêu cầu").click()
            page.wait_for_load_state()

        def open_return(page, area, code):
            page.goto(f"{BASE}/{area}")
            page.locator("tbody tr", has_text=code).locator("a[href*='/Details/']").first.click()
            page.wait_for_load_state()

        @case("E2E-15", "BUY-11, SEL-05, ADM-05", "Đổi trả sách giấy: seller từ chối, Admin xử người mua đúng", "Đơn Đã hoàn tiền, kho được cộng lại")
        def _(shots):
            code, order_id = S["cod"]["other"]
            request_return(order_id, "Sách bị rách bìa")
            shots.append(shot(S["buyer"], "15-yeu-cau-doi-tra", full=True))
            check(status(S["buyer"], order_id) == "Trả hàng", "Đơn chưa sang Trả hàng")
            second = S["seller2_page"]
            open_return(second, "Seller/Returns", code)
            second.fill("#rejectReason", "Sách nguyên vẹn khi gửi đi")
            shots.append(shot(second, "15-seller-tu-choi", full=True))
            second.get_by_role("button", name="Từ chối & Chuyển Admin").click()
            second.wait_for_load_state()
            open_return(admin, "Admin/Disputes", code)
            admin.check("#buyerWins")
            admin.fill("#adminNote", "Ảnh cho thấy sách rách")
            shots.append(shot(admin, "15-admin-phan-xu", full=True))
            admin.get_by_role("button", name="Lưu quyết định").click()
            admin.wait_for_load_state()
            check(status(S["buyer"], order_id) == "Đã hoàn tiền", "Đơn chưa sang Đã hoàn tiền")
            shots.append(shot(S["buyer"], "15-da-hoan-tien", full=True))

        @case("E2E-16", "BR-17", "Khiếu nại ebook, seller đồng ý", "Hoàn tiền, thu hồi quyền: không đọc được nữa")
        def _(shots):
            code, order_id = S["ebook_order"]
            request_return(order_id, "Tệp không mở được")
            open_return(S["seller"], "Seller/Returns", code)
            S["seller"].get_by_role("button", name="Đồng ý & Hoàn tiền").click()
            S["seller"].wait_for_load_state()
            check(status(S["buyer"], order_id) == "Đã hoàn tiền", "Đơn chưa hoàn tiền")
            blocked = S["buyer"].goto(BASE + S["viewer"].replace("Viewer", "File")).status
            check(blocked == 404, f"Vẫn mở được PDF, mã {blocked}")
            S["buyer"].goto(f"{BASE}/Buyer/Library")
            check(EBOOK not in S["buyer"].locator("main").inner_text(), "Ebook vẫn còn trong tủ")
            shots.append(shot(S["buyer"], "16-tu-ebook-sau-hoan-tien"))

        # ---------- 6. Hoàn tất, ví, chi trả ----------
        app.restart(ReturnWindow="00:00:01", PaymentTimeout="00:00:02", ConfirmationTimeout="00:00:02")

        @case("E2E-17", "BR-08, SEL-06", "Hết hạn đổi trả, tiền vào ví", "Đơn Hoàn tất; ví tăng đúng 200.000 − hoa hồng 5% − phí 2% của 230.000")
        def _(shots):
            run_job(admin, "completion")
            shots.append(shot(admin, "17-chay-job", full=True))
            check(status(S["buyer"], S["cod"]["mine"][1]) == "Hoàn tất", "Đơn chưa Hoàn tất")
            S["balance"] = balance(S["seller"])
            shots.append(shot(S["seller"], "17-vi-seller", full=True))
            check(S["balance"] == 200_000 - 10_000 - 4_600, f"Số dư ví {S['balance']:,}")
            return f"Số dư khả dụng {S['balance']:,} ₫".replace(",", ".")

        def request_payout(amount):
            page = S["seller"]
            page.goto(f"{BASE}/Seller/Finance")
            page.fill("#PayoutForm_Amount", str(amount))
            page.fill("#PayoutForm_BankAccountInfo", "Ngân hàng Mẫu - 0000123456 - NGUYEN VAN BAN")
            page.get_by_role("button", name="Gửi yêu cầu").click()
            page.wait_for_load_state()

        @case("E2E-18", "ADM-07", "Rút quá số dư", "Bị từ chối, số dư không đổi")
        def _(shots):
            request_payout(S["balance"] + 1000)
            message = S["seller"].locator(".alert-danger, .text-danger, .validation-summary-errors").filter(has_text=re.compile(r"\S")).first.inner_text().strip()
            shots.append(shot(S["seller"], "18-rut-qua-so-du"))
            check(balance(S["seller"]) == S["balance"], "Số dư bị đổi")
            return message

        @case("E2E-19", "SEL-06, ADM-07", "Rút 100.000, Admin chi trả", "Yêu cầu Đã chi trả, số dư giảm 100.000")
        def _(shots):
            request_payout(100_000)
            admin.goto(f"{BASE}/Admin/Payouts")
            shots.append(shot(admin, "19-admin-chi-tra", full=True))
            admin.locator("tbody tr", has_text="100.000").get_by_role("button", name="Duyệt & Đánh dấu Đã chi trả").first.click()
            admin.wait_for_load_state()
            left = balance(S["seller"])
            shots.append(shot(S["seller"], "19-vi-sau-chi-tra", full=True))
            check(left == S["balance"] - 100_000, f"Số dư còn {left:,}")
            expect(S["seller"].locator("main")).to_contain_text("Đã chi trả")

        @case("E2E-20", "BR-02, BR-03", "Quá hạn thanh toán và quá hạn xác nhận", "Job hủy cả 2 đơn, kho trả lại")
        def _(shots):
            page = S["other"]
            add_to_cart(page, S["paper"], "Bìa mềm", 1)
            checkout(page, "vnpay")
            unpaid = orders(page, 1)[0][1]
            add_to_cart(page, S["paper"], "Bìa mềm", 1)
            checkout(page, "cod")
            unconfirmed = orders(page, 1)[0][1]
            page.wait_for_timeout(2500)
            run_job(admin, "payment")
            run_job(admin, "confirmation")
            check([status(page, unpaid), status(page, unconfirmed)] == ["Đã hủy", "Đã hủy"], "Có đơn chưa bị hủy")
            shots.append(shot(page, "20-tu-huy-qua-han", full=True))
            page.goto(BASE + S["paper"])
            expect(page.locator("label.bh-sku", has_text="Bìa mềm")).to_contain_text("Còn 2 cuốn")

        @case("E2E-21", "ADM-04, ADM-11", "Dashboard và đơn toàn sàn", "4 chỉ số hiện đúng; số seller bằng số shop đã duyệt")
        def _(shots):
            admin.goto(f"{BASE}/Admin/Orders")
            shots.append(shot(admin, "21-don-toan-san"))
            admin.goto(f"{BASE}/Admin")
            shots.append(shot(admin, "21-dashboard"))
            text = admin.locator("main").inner_text()
            shown = {k: money(re.search(k + r"[^\d]*([\d.]+)", text).group(1)) for k in ("GMV\\)", "Số đơn", "Doanh thu sàn", "Số seller")}
            gmv, revenue = query("select coalesce(sum(Total),0), coalesce(sum(CommissionAmount+PaymentFeeAmount),0) from Orders where Status='Completed'")[0]
            expected = [gmv, query("select count(*) from Orders")[0][0], revenue, query("select count(*) from Shops where Status='Approved'")[0][0]]
            check(list(shown.values()) == expected, f"Hiện {list(shown.values())}, database {expected}")
            return "GMV {:,}, {} đơn, doanh thu sàn {:,}, {} seller".format(*shown.values()).replace(",", ".", 0)

        @case("E2E-22", "BR-13", "Đánh giá sau 30 ngày kể từ khi nhận hàng", "Không cho đánh giá (requirement: trong 30 ngày)")
        def _(shots):
            page = S["buyer"]
            add_to_cart(page, S["paper"], "Bìa mềm", 1)
            app.restart(ReturnWindow="00:30:00")
            checkout(page, "cod")
            _, order_id = orders(page, 1)[0]
            seller_step(S["seller"], order_id, "Xác nhận & sinh mã vận đơn")
            seller_step(S["seller"], order_id, "đã giao")
            age_delivery(order_id, 31)
            page.goto(f"{BASE}/Buyer/Reviews")
            invited = page.locator(f"a[href*='orderId={order_id}']").count()
            shots.append(shot(page, "22-danh-gia-sau-31-ngay"))
            check(invited == 0, "Đơn giao cách đây 31 ngày vẫn được mời đánh giá")

        # ---------- Chụp các màn hình chính cho báo cáo, và kiểm tra 360px ----------
        @case("E2E-23", "NFR-11", "Mở các trang chính ở độ rộng 360px", "Không trang nào bị tràn ngang")
        def _(shots):
            phone, seller = login(browser, BUYER, width=360), login(browser, SELLER, width=360)
            pages = [(phone, "trang-chu", "/"), (phone, "tim-sach", "/Buyer/Catalog"), (phone, "chi-tiet-sach", S["paper"]), (phone, "gio-hang", "/Buyer/Cart"),
                     (phone, "don-mua", "/Buyer/Orders"), (phone, "tu-ebook", "/Buyer/Library"), (phone, "danh-gia", "/Buyer/Reviews"), (phone, "so-dia-chi", "/Buyer/Addresses"),
                     (phone, "doi-tra", "/Buyer/Returns"), (phone, "thong-bao", "/Notifications"), (seller, "seller-tong-quan", "/Seller"), (seller, "seller-sach", "/Seller/Products"),
                     (seller, "seller-don", "/Seller/Orders"), (seller, "seller-vi", "/Seller/Finance")]
            wide = []
            for page, name, path in pages:
                page.goto(BASE + path)
                shots.append(shot(page, f"360-{name}"))
                extra = page.evaluate("document.documentElement.scrollWidth - document.documentElement.clientWidth")
                if extra > 0:
                    wide.append(f"{path} tràn {extra}px")
            check(not wide, "; ".join(wide))

        @case("E2E-24", "BUY-02, BUY-03, BUY-06, NFR-12", "Trang chủ, tìm không dấu, trang shop, trang 404", "Trang mở được, tìm \"so do\" ra \"Số đỏ\", 404 tiếng Việt")
        def _(shots):
            page = login(browser, BUYER)
            for name, path in [("trang-chu", "/"), ("tim-sach", "/Buyer/Catalog?q=so do"), ("trang-shop", f"/Buyer/Shop?sellerId={S['seller2']}"), ("so-dia-chi", "/Buyer/Addresses"),
                               ("thong-bao", "/Notifications"), ("danh-gia", "/Buyer/Reviews"), ("doi-tra", "/Buyer/Returns"), ("404", "/khong-co-trang-nay")]:
                response = page.goto(BASE + path)
                page.wait_for_timeout(400)
                shots.append(shot(page, f"24-{name}"))
                check(response.status == (404 if name == "404" else 200), f"{path}: {response.status}")
                if name == "tim-sach":
                    expect(page.locator("main")).to_contain_text("Số đỏ")
                if name == "404":
                    expect(page.locator("body")).to_contain_text("Không tìm thấy trang")
            seller = S["seller"]
            for name, path in [("seller-sach", "/Seller/Products"), ("seller-don", "/Seller/Orders"), ("seller-doi-tra", "/Seller/Returns")]:
                seller.goto(BASE + path)
                shots.append(shot(seller, f"24-{name}"))
    finally:
        ok = save_results("ket-qua.json")
        browser.close()
        playwright.stop()
        app.stop()
        mailbox.stop()
    return ok


def seller_id(page, keyword):
    page.goto(BASE + book_url(page, keyword))
    return re.search(r"sellerId=([^&\"]+)", page.content()).group(1)


if __name__ == "__main__":
    SHOTS.mkdir(parents=True, exist_ok=True)
    WORK.mkdir(parents=True, exist_ok=True)
    if Path(WORK / "e2e.db").exists() and not SQL_CONNECTION:
        sys.exit(f"{WORK / 'e2e.db'} đã có. Dùng thư mục E2E_WORK_DIR mới.")
    sys.exit(0 if main() else 1)
