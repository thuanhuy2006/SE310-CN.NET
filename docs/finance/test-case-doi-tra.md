# Test Case — Đổi trả, khiếu nại ebook và phân xử

Yêu cầu: **BUY-11**, **SEL-05**, **ADM-05** · **BR-04**, **BR-06**, **BR-07**, **BR-08**, **BR-17** · **NFR-06**, **NFR-09**  
Đặc tả: [SRS đổi trả](SRS-doi-tra.md)  
Kiểm thử tự động: `tests/BookHaven.Finance.Checks/ReturnChecks.cs` (`dotnet run --project tests/BookHaven.Finance.Checks`). Mã E2E xem [biên bản test trọn luồng](../ket-qua-test-tron-luong.md).

| Mã TC | Yêu cầu / Rule | Kịch bản kiểm thử | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-R01 | BUY-11, BR-06 | Gửi yêu cầu cho đơn giao cách đây 8 ngày (hạn 7 ngày) | Bị từ chối | ✔ |
| TC-R02 | BUY-11 | Gửi yêu cầu cho đơn chưa giao; cho đơn của người mua khác | Bị từ chối cả hai | ✔ |
| TC-R03 | BUY-11, BR-17 | Ebook: chọn lý do đổi ý hoặc lý do chỉ dành cho sách giấy | Bị từ chối, chỉ nhận lý do tệp lỗi hoặc sai nội dung | ✔ |
| TC-R04 | BUY-11, NFR-06 | Ảnh bằng chứng là tệp giả đuôi `.jpg`; ảnh quá dung lượng | Bị từ chối, không lưu tệp | ✔ |
| TC-R05 | BUY-11 | Gửi yêu cầu hợp lệ cho đơn sách giấy vừa nhận | Đơn chuyển *Trả hàng*, yêu cầu chờ seller; ảnh lưu bằng tên GUID | ✔ + E2E-15 |
| TC-R06 | BUY-11 | Gửi yêu cầu lần 2 cho cùng một đơn | Bị từ chối | ✔ |
| TC-R07 | BUY-11, BR-17 | Khiếu nại ebook vì tệp không mở được | Tạo khiếu nại ebook, số tiền hoàn bằng giá ebook | ✔ + E2E-16 |
| TC-R08 | SEL-05 | Seller khác đồng ý hoặc từ chối yêu cầu | Bị từ chối | ✔ |
| TC-R09 | SEL-05, BR-04, NFR-09 | Seller đồng ý yêu cầu 2 cuốn; bấm đồng ý lần 2 | Đơn *Đã hoàn tiền*, kho cộng lại 2 cuốn, ghi sổ 1 lần; lần 2 bị chặn, kho không cộng thêm | ✔ |
| TC-R10 | SEL-05, BR-17 | Seller đồng ý khiếu nại ebook | Hoàn tiền, thu hồi quyền đọc, ebook biến mất khỏi Tủ | ✔ + E2E-16 |
| TC-R11 | SEL-05 | Seller từ chối, bỏ trống lý do rồi nhập lý do | Thiếu lý do thì bị chặn; có lý do thì chuyển Admin, đơn vẫn *Trả hàng* | ✔ + E2E-15 |
| TC-R12 | ADM-05 | Admin phân xử khi seller chưa trả lời; thiếu ghi chú; dữ liệu đã bị người khác thay đổi | Bị từ chối cả ba | ✔ |
| TC-R13 | ADM-05, BR-04, NFR-09 | Admin xử người mua đúng, rồi gửi lại quyết định | Đơn *Đã hoàn tiền*, kho cộng lại 1 lần, không cộng tiền cho seller | ✔ + E2E-15 |
| TC-R14 | ADM-05, BR-17 | Admin xử người mua đúng với khiếu nại ebook | Hoàn tiền và thu hồi quyền đọc | ✔ |
| TC-R15 | ADM-05, BR-08 | Admin xử seller đúng, rồi gửi lại quyết định | Đơn *Hoàn tất*, ví seller được cộng đúng 1 lần, kho không đổi | ✔ |
| TC-R16 | ADM-05 | Seller im lặng quá `ReturnResponseTimeout` | Yêu cầu vào danh sách của Admin và phân xử được; chưa quá hạn thì không | ✔ + RS-07 |
