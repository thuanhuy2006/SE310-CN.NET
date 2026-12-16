# Nguồn bìa và ấn bản Foliom (demo SQLite)

Nguồn dữ liệu dùng để seed và cho nội dung chương demo của trình đọc ebook (`DemoEditions.GetChapters`): [`DemoEditions.cs`](../src/BookHaven.Web/Data/DemoEditions.cs). Sáu mục bổ sung là **ấn bản EPUB tiếng Anh do Standard Ebooks phát hành**, không phải bìa của SKU giấy hay PDF. Bìa là ảnh `og:image` công khai của từng trang ấn bản, thu nhỏ và nén sang WebP 400 × 600 trong `wwwroot/covers`; trình duyệt không hotlink.

Standard Ebooks công bố nội dung họ sản xuất theo [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) ở chân trang từng ấn bản. Các trang đã kiểm tra không công bố ISBN, số trang, dịch giả hay năm in cho các EPUB này, nên không ghi các trường đó. Mô tả tiếng Việt tự viết; giá và trạng thái hàng là dữ liệu demo BookHaven, không phải giá của Standard Ebooks. Nguồn cung cấp ebook miễn phí; checkout demo không bán hoặc cấp tệp EPUB thật.

| Tựa / tác giả | Trang ấn bản | Ảnh gốc → tệp local |
| --- | --- | --- |
| Pride and Prejudice · Jane Austen | [Ấn bản](https://standardebooks.org/ebooks/jane-austen/pride-and-prejudice) | [Bìa](https://standardebooks.org/ebooks/jane-austen/pride-and-prejudice/downloads/cover.jpg) → `pride-and-prejudice.webp` |
| Frankenstein · Mary Shelley | [Ấn bản](https://standardebooks.org/ebooks/mary-shelley/frankenstein) | [Bìa](https://standardebooks.org/ebooks/mary-shelley/frankenstein/downloads/cover.jpg) → `frankenstein.webp` |
| Alice’s Adventures in Wonderland · Lewis Carroll | [Ấn bản minh họa John Tenniel](https://standardebooks.org/ebooks/lewis-carroll/alices-adventures-in-wonderland/john-tenniel) | [Bìa](https://standardebooks.org/ebooks/lewis-carroll/alices-adventures-in-wonderland/john-tenniel/downloads/cover.jpg) → `alice.webp` |
| A Christmas Carol · Charles Dickens | [Ấn bản](https://standardebooks.org/ebooks/charles-dickens/a-christmas-carol) | [Bìa](https://standardebooks.org/ebooks/charles-dickens/a-christmas-carol/downloads/cover.jpg) → `a-christmas-carol.webp` |
| Treasure Island · Robert Louis Stevenson | [Ấn bản](https://standardebooks.org/ebooks/robert-louis-stevenson/treasure-island) | [Bìa](https://standardebooks.org/ebooks/robert-louis-stevenson/treasure-island/downloads/cover.jpg) → `treasure-island.webp` |
| The Picture of Dorian Gray · Oscar Wilde | [Ấn bản](https://standardebooks.org/ebooks/oscar-wilde/the-picture-of-dorian-gray) | [Bìa](https://standardebooks.org/ebooks/oscar-wilde/the-picture-of-dorian-gray/downloads/cover.jpg) → `dorian-gray.webp` |

Sáu tựa demo cũ giữ nguyên. Chưa có chứng cứ đủ để gắn một bìa cụ thể cho các SKU cũ, gồm Dế mèn phiêu lưu ký và tên fixture `Truyện Kiều (bản 1925)`; giao diện dùng placeholder. Các ấn bản mới chỉ được thêm trong Development + SQLite theo tài khoản seller demo và tựa; Bìa, tác giả, mô tả của các ấn bản này lưu trong Product như sách thường; trình đọc chỉ lấy nội dung chương demo theo tựa. SQL Server không seed hoặc suy ra metadata theo tựa.
