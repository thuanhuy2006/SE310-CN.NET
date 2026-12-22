# Test case — Ebook PDF

Đặc tả: [SRS](SRS-ebook-pdf.md). Chạy bộ tự động:

```powershell
dotnet run --project tests/BookHaven.Checks
dotnet run --project tests/BookHaven.Storefront.Checks
dotnet run --project tests/BookHaven.Orders.Checks
dotnet run --project tests/BookHaven.Finance.Checks
```

Cột **Cách kiểm tra**: *Tự động* = đã có kiểm tra trong bộ được ghi tên · *Trọn luồng* = kiểm tra trên giao diện trong P5-08 · *Thủ công* = làm tay. TC-EB-01 đến TC-EB-12 giữ mã của [tài liệu bàn giao](../ebook-pdf-handoff.md).

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-EB-01 | SEL-11, NFR-06 | Seller tải tệp đuôi khác `.pdf`; tệp giả đổi đuôi `.pdf`; tệp rỗng; tệp trên 20 MB | Đều bị từ chối | Tự động: BookHaven.Checks |
| TC-EB-02 | SEL-11 | Lần đầu tải PDF, bỏ trống ảnh giấy tờ | Từ chối, yêu cầu ảnh giấy tờ | Tự động: BookHaven.Checks |
| TC-EB-03 | SEL-11, ADM-02 | Tải PDF và giấy tờ hợp lệ lên sách Đã duyệt | Tên tệp là GUID; sách về Chờ duyệt | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-04 | SEL-11 | Thay PDF, không đổi ảnh giấy tờ | PDF cũ bị xóa khỏi đĩa, giữ ảnh giấy tờ cũ | Tự động: BookHaven.Checks |
| TC-EB-05 | SEL-11 | Thêm giỏ và đặt hàng ebook chưa có tệp | Bị chặn ở giỏ hàng và checkout; trang sách khóa chọn, ghi "Chưa có tệp phát hành" | Tự động: BookHaven.Checks (giỏ, checkout); Thủ công (trang sách) |
| TC-EB-06 | BR-16 | Chọn COD khi có ebook | Bị chặn, giỏ và tồn kho giữ nguyên | Tự động: Orders.Checks; Trọn luồng |
| TC-EB-07 | BR-16, BUY-18 | Thanh toán online thành công đơn ebook | Đơn *Đã giao*, có 1 quyền đọc, ebook có ngay trong Tủ, 0/5 lượt | Tự động: BookHaven.Checks, Orders.Checks; Trọn luồng |
| TC-EB-08 | BUY-18 | Mở xem PDF trực tuyến | Xem được, số lượt tải không đổi | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-09 | BR-18 | Tải 5 lần, rồi tải lần 6 | Lần 1–5 được, lần 6 bị từ chối, vẫn đọc trực tuyến được | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-10 | BR-17 | Thu hồi quyền của đơn đã mua | Xem, mở tệp, tải đều bị chặn; ebook biến mất khỏi Tủ | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-11 | BUY-18 | Admin gỡ sách, hoặc seller ẩn sách sau khi có người mua | Người chưa mua 404; người đã mua vẫn đọc được | Tự động: BookHaven.Checks (gỡ), Storefront.Checks (ẩn và gỡ) |
| TC-EB-12 | BUY-05, BUY-18 | Mở sách không thuộc 6 ấn bản mẫu | Không có nút Đọc thử, không có chương tự sinh | Tự động: BookHaven.Checks, Storefront.Checks |
| TC-EB-13 | SEL-11, NFR-06 | Ảnh giấy tờ giả đổi đuôi `.png`; ảnh trên 5 MB | Từ chối | Tự động: BookHaven.Checks |
| TC-EB-14 | BR-18, NFR-06 | Mở tệp bằng tên chứa `../`; tải tệp có tên chứa đường dẫn | Không mở được; tên gốc được làm sạch | Tự động: BookHaven.Checks |
| TC-EB-15 | BR-18, NFR-08 | Mở thẳng `/App_Data/ebooks/<tên tệp>` | 404 | Thủ công (đã thử, xem [rà soát bảo mật](../security-checklist.md) mục 7) |
| TC-EB-16 | SEL-11, NFR-05 | Seller B tải tệp vào phiên bản của Seller A; tải tệp vào phiên bản sách giấy | Từ chối | Tự động: BookHaven.Checks |
| TC-EB-17 | SEL-11 | Đổi phiên bản sách giấy đang nằm trong giỏ thành ebook chưa có tệp | Giỏ đánh dấu không mua được, checkout từ chối | Tự động: BookHaven.Checks |
| TC-EB-18 | SEL-11, ADM-02 | Tải tệp lên sách đang bị gỡ | Lưu tệp, sách vẫn Bị gỡ | Tự động: BookHaven.Checks |
| TC-EB-19 | ADM-02 | Admin duyệt sách có ebook thiếu tệp | Không duyệt được, sách vẫn Chờ duyệt | Tự động: BookHaven.Checks |
| TC-EB-20 | ADM-02 | Admin mở trang duyệt sách đã có tệp | Thấy tên, dung lượng; mở được PDF và ảnh giấy tờ; duyệt được | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-21 | NFR-08 | Seller, người mua mở link PDF và ảnh giấy tờ của Admin | Trang không có quyền | Thủ công (đã thử, xem [rà soát bảo mật](../security-checklist.md) mục 7) |
| TC-EB-22 | BUY-18, NFR-05 | Người chưa mua mở trình xem và tải tệp của người khác | Từ chối (404 trên web) | Tự động: BookHaven.Checks |
| TC-EB-23 | BR-16 | Cấp quyền 2 lần cho cùng đơn; VNPay gửi lại kết quả | Vẫn chỉ có 1 quyền | Tự động: BookHaven.Checks, Orders.Checks |
| TC-EB-24 | BR-16 | Mua sách giấy và ebook cùng shop, thanh toán online | 2 đơn con: đơn giấy *Chờ xác nhận*, đơn ebook *Đã giao*, ebook không có phí ship | Tự động: Orders.Checks |
| TC-EB-25 | BR-17 | Khiếu nại ebook, seller chấp nhận hoặc Admin xử người mua đúng | Hoàn tiền và thu hồi quyền | Tự động: Finance.Checks; Trọn luồng |
| TC-EB-26 | BUY-18 | Mua lại cùng ebook ở đơn khác | Tủ chỉ có 1 dòng, theo đơn mới nhất | Tự động: Storefront.Checks |
| TC-EB-27 | BUY-18 | Mở Tủ khi có đơn chờ xác nhận, đơn đã hoàn tiền, đơn sách giấy | Các đơn này không hiện | Tự động: Storefront.Checks |
| TC-EB-28 | BUY-18 | Đơn ebook cũ chưa có quyền | Tự cấp bù, tải được | Tự động: BookHaven.Checks |
| TC-EB-29 | BUY-18 | Khách đọc thử ấn bản mẫu, mở chương 3 | Đọc được 2 chương đầu; chương 3 bị khóa và không gửi chữ xuống trình duyệt | Tự động: Storefront.Checks |
| TC-EB-30 | BUY-18 | Người đã mua mở trình đọc theo chương | Đọc mọi chương, có email và mã đơn | Tự động: Storefront.Checks |
| TC-EB-31 | BR-18 | Gửi nhiều yêu cầu tải cùng lúc khi còn 1 lượt | Chỉ 1 lần thành công | Thủ công |
| TC-EB-32 | SEL-11, BR-17 | Seller thay PDF của sách đã bán, Admin duyệt sau | Trước khi duyệt người mua đọc bản cũ; duyệt xong đọc bản mới | Tự động: BookHaven.Checks; Trọn luồng |
| TC-EB-33 | BUY-18 | Mua lại ebook đang có, còn lượt tải | Bị chặn ở giỏ và lúc đặt hàng; hết lượt tải thì mua được | Tự động: Orders.Checks; Trọn luồng |
