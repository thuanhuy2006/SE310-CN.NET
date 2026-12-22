# ERD tổng — BookHaven

Sơ đồ dữ liệu của toàn hệ thống, vẽ theo code: 6 file `src/BookHaven.Web/Data/ApplicationDbContext*.cs`, thư mục `Models/` và `Data/Migrations/ApplicationDbContextModelSnapshot.cs` (sau migration `AddEbookApprovedVersion`, 22/12/2026). Tên trong sơ đồ là **tên bảng** trong SQL Server.

Có 25 bảng nghiệp vụ (kể cả `AspNetUsers`). ASP.NET Core Identity tạo thêm `AspNetRoles`, `AspNetUserRoles` (có vẽ ở mục 2) và `AspNetRoleClaims`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens` (không dùng trong nghiệp vụ, không vẽ).

**Cách đọc**

- Nhãn trên đường nối của sơ đồ cụm: `cột khóa ngoại, hành vi khi xóa bản ghi cha`. `Restrict` là không cho xóa cha khi còn con, `Cascade` là xóa cha thì xóa luôn con.
- `PK` khóa chính, `FK` khóa ngoại, `UK` duy nhất. Khóa duy nhất gồm nhiều cột ghi trong bảng dưới mỗi sơ đồ.
- Tiền là `bigint` (đồng). Trạng thái là enum lưu dạng chuỗi. Thời gian lưu UTC.
- Sơ đồ chỉ ghi cột chính, không ghi hết mọi cột.

## 1. Sơ đồ tổng (chỉ quan hệ)

Không vẽ các khóa ngoại phụ trỏ về người duyệt (`ReviewedById`, `ApprovedBy`, `AdminId`); xem sơ đồ cụm.

```mermaid
erDiagram
    AspNetUsers ||--o| Shops : "sở hữu"
    AspNetUsers ||--o{ Addresses : "sổ địa chỉ"
    AspNetUsers ||--o{ Notifications : "nhận"
    AspNetUsers ||--o{ Products : "seller đăng"
    AspNetUsers ||--o{ CartItems : "giỏ hàng"
    AspNetUsers ||--o{ OrderGroups : "người mua đặt"
    AspNetUsers ||--o{ Orders : "seller nhận"
    AspNetUsers ||--o{ EbookLicenses : "quyền đọc"
    AspNetUsers ||--o{ Reviews : "viết"
    AspNetUsers ||--o{ ReturnRequests : "gửi / phản hồi"
    AspNetUsers ||--o| SellerWallets : "ví seller"
    AspNetUsers ||--o{ LedgerEntries : "giao dịch ví"
    AspNetUsers ||--o{ Payouts : "rút tiền"
    Categories |o--o{ Categories : "cha - con"
    Categories ||--o{ Products : "phân loại"
    Categories ||--o{ CategoryCommissions : "hoa hồng riêng"
    Products ||--o{ Skus : "định dạng bán"
    Skus ||--o| EbookFiles : "tệp PDF"
    Skus ||--o{ EbookLicenses : "được cấp"
    Skus ||--o{ CartItems : "trong giỏ"
    Skus ||--o{ OrderItems : "được mua"
    OrderGroups ||--o{ Orders : "tách đơn con"
    OrderGroups ||--o{ Payments : "thanh toán"
    FeeVersions ||--o{ CategoryCommissions : "gồm"
    FeeVersions |o--o{ Orders : "biểu phí áp dụng"
    Orders ||--o{ OrderItems : "gồm"
    Orders ||--o{ OrderEvents : "lịch sử"
    Orders ||--o{ EbookLicenses : "cấp quyền"
    Orders ||--o{ Reviews : "được đánh giá"
    Orders ||--o| Shipments : "vận đơn"
    Orders ||--o| ReturnRequests : "đổi trả"
    Orders |o--o{ LedgerEntries : "ghi có / phí"
    Shipments ||--o{ ShipmentEvents : "lịch sử"
    Payouts |o--o{ LedgerEntries : "chi trả"
    StaticPages {
        string Slug UK
    }
```

## 2. Tài khoản và shop

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : "UserId, Cascade"
    AspNetRoles ||--o{ AspNetUserRoles : "RoleId, Cascade"
    AspNetUsers ||--o| Shops : "OwnerId, Restrict"
    AspNetUsers |o--o{ Shops : "ReviewedById, Restrict"
    AspNetUsers ||--o{ Addresses : "UserId, Cascade"
    AspNetUsers ||--o{ Notifications : "UserId, Cascade"
    AspNetUsers {
        string Id PK
        string Email
        string FullName "tối đa 100"
        string PasswordHash
        int AccessFailedCount "khóa sau 5 lần sai"
        datetimeoffset LockoutEnd
    }
    AspNetRoles {
        string Id PK
        string Name "Buyer, Seller, Admin"
    }
    AspNetUserRoles {
        string UserId PK, FK
        string RoleId PK, FK
    }
    Shops {
        int Id PK
        string OwnerId FK, UK
        string Name
        string BusinessType "cá nhân, hộ KD, doanh nghiệp"
        string TaxCode
        string DocumentPath "ảnh giấy tờ, ngoài wwwroot"
        string BankName
        string BankAccountNumber
        string BankAccountHolder
        string Status "Pending, NeedsMoreInfo, Approved, Rejected"
        string ReviewNote
        string ReviewedById FK
        datetime TermsAcceptedAt
        datetime SubmittedAt
    }
    Addresses {
        int Id PK
        string UserId FK
        string RecipientName
        string Phone
        string Province
        string Ward
        string Street
        bool IsDefault
    }
    Notifications {
        int Id PK
        string UserId FK
        string Type
        int RefId "id đơn hoặc shop liên quan"
        string Title
        string Message
        string LinkUrl
        bool IsRead
        datetime CreatedAt
    }
    StaticPages {
        int Id PK
        string Slug UK
        string Title
        string Content
        datetime UpdatedAt
        string UpdatedBy "tên tài khoản, không phải khóa ngoại"
    }
```

| Bảng | Ràng buộc đáng chú ý |
|---|---|
| `Shops` | `OwnerId` duy nhất: mỗi tài khoản tối đa 1 shop |
| `Addresses` | Không có unique cho địa chỉ mặc định; `AddressService` bảo đảm chỉ có 1. Tối đa 10 địa chỉ mỗi tài khoản |
| `StaticPages` | `Slug` duy nhất. Bảng độc lập, chứa 3 trang chính sách |

## 3. Sách, ebook và đánh giá

```mermaid
erDiagram
    Categories |o--o{ Categories : "ParentId, Restrict"
    Categories ||--o{ Products : "CategoryId, Restrict"
    AspNetUsers ||--o{ Products : "SellerId, Restrict"
    AspNetUsers |o--o{ Products : "ReviewedById, Restrict"
    Products ||--o{ Skus : "ProductId, Cascade"
    Skus ||--o| EbookFiles : "SkuId, Cascade"
    Skus ||--o{ EbookLicenses : "SkuId, Restrict"
    Orders ||--o{ EbookLicenses : "OrderId, Restrict"
    AspNetUsers ||--o{ EbookLicenses : "BuyerId, Restrict"
    Orders ||--o{ Reviews : "OrderId, Restrict"
    AspNetUsers ||--o{ Reviews : "BuyerId, Restrict"
    Categories {
        int Id PK
        string Name
        string NormalizedName
        int ParentId FK "null = cấp 1"
        int Version "chống ghi đè"
    }
    Products {
        int Id PK
        string Title
        string NormalizedTitle "tìm không dấu"
        int CategoryId FK
        string SellerId FK
        string Author
        string Publisher
        int PublishYear
        int PageCount
        string Isbn
        string Description
        string CoverImagePath
        bool IsPublished "seller bật bán"
        bool IsFeatured
        int FeaturedSortOrder
        string ModerationStatus "Pending, Approved, Rejected, Removed"
        string ModerationNote "lý do từ chối hoặc gỡ"
        string ReviewedById FK
        datetime ReviewedAt
    }
    Skus {
        int Id PK
        int ProductId FK
        string Name "bìa mềm, bìa cứng, ebook..."
        string Format "Physical, Ebook"
        bigint Price
        int Stock "null với ebook"
        rowversion RowVersion
    }
    EbookFiles {
        int Id PK
        int SkuId FK, UK
        string StoredName "GUID trong App_Data/ebooks"
        string OriginalName
        bigint SizeBytes
        string ApprovedStoredName "bản đã duyệt, người mua đọc khi chờ duyệt bản mới"
        string ApprovedOriginalName
        bigint ApprovedSizeBytes
        string LicenseImageName "ảnh giấy tờ quyền phân phối"
        datetime UploadedAt
    }
    EbookLicenses {
        int Id PK
        string BuyerId FK
        int SkuId FK
        int OrderId FK
        datetime GrantedAt
        int DownloadCount "0 đến 5"
        bool IsRevoked
        datetime RevokedAt
    }
    Reviews {
        int Id PK
        int OrderId FK
        int ProductId "không có khóa ngoại"
        string BuyerId FK
        string SellerId "không có khóa ngoại"
        int Rating "1 đến 5"
        string Comment
        datetime CreatedAt
    }
```

| Bảng | Ràng buộc đáng chú ý |
|---|---|
| `Categories` | Duy nhất `(ParentId, NormalizedName)` với thể loại con, `NormalizedName` với thể loại cấp 1. CHECK không tự làm cha chính mình. Giới hạn 2 cấp kiểm tra ở `CategoryStore` |
| `Products` | Người mua chỉ thấy sách có `IsPublished = 1` **và** `ModerationStatus = Approved` |
| `Skus` | CHECK `Stock` null hoặc ≥ 0. `RowVersion` chống ghi đè đồng thời |
| `EbookFiles` | `SkuId` duy nhất: mỗi SKU ebook 1 tệp. CHECK `SizeBytes > 0` |
| `EbookLicenses` | Duy nhất `(OrderId, SkuId)`: cấp quyền nhiều lần vẫn chỉ 1 dòng. CHECK `DownloadCount` từ 0 đến 5 |
| `Reviews` | Duy nhất `(OrderId, ProductId)`: 1 lần/sản phẩm/đơn |

## 4. Giỏ hàng, đơn hàng, thanh toán và phí

```mermaid
erDiagram
    AspNetUsers ||--o{ CartItems : "BuyerId, Cascade"
    Skus ||--o{ CartItems : "SkuId, Cascade"
    AspNetUsers ||--o{ OrderGroups : "BuyerId, Restrict"
    OrderGroups ||--o{ Orders : "OrderGroupId, Cascade"
    AspNetUsers ||--o{ Orders : "SellerId, Restrict"
    FeeVersions |o--o{ Orders : "FeeVersionId, Restrict"
    Orders ||--o{ OrderItems : "OrderId, Cascade"
    Skus ||--o{ OrderItems : "SkuId, Restrict"
    Orders ||--o{ OrderEvents : "OrderId, Cascade"
    OrderGroups ||--o{ Payments : "OrderGroupId, Cascade"
    FeeVersions ||--o{ CategoryCommissions : "FeeVersionId, Cascade"
    Categories ||--o{ CategoryCommissions : "CategoryId, Cascade"
    CartItems {
        int Id PK
        string BuyerId FK
        int SkuId FK
        int Quantity
        bool IsSelected "chọn để thanh toán"
    }
    OrderGroups {
        int Id PK
        string Code UK
        string BuyerId FK
        string PaymentMethod "Cod, VnPay"
        string RecipientName
        string Phone
        string Address "chép lúc đặt"
        bigint ItemsTotal
        bigint ShippingTotal
        bigint GrandTotal
        datetime PaidAt
    }
    Orders {
        int Id PK
        string Code UK
        int OrderGroupId FK
        string SellerId FK
        string Status "8 trạng thái"
        bool IsEbookOnly
        bigint ItemsTotal
        bigint ShippingFee
        bigint Total
        bigint CommissionAmount
        decimal PaymentFeeRate
        bigint PaymentFeeAmount
        bigint SellerIncome
        int FeeVersionId FK
        datetime DeliveredAt
        datetime CompletedAt
        string RefundStatus "None, Pending, Done"
        bigint RefundAmount
        int Version "chống ghi đè"
    }
    OrderItems {
        int Id PK
        int OrderId FK
        int SkuId FK
        int ProductId "không có khóa ngoại"
        int CategoryId "không có khóa ngoại"
        string Title "chép lúc đặt"
        string SkuName
        bigint UnitPrice
        int Quantity
        bigint LineTotal
        decimal CommissionRate
        bigint CommissionAmount
    }
    OrderEvents {
        int Id PK
        int OrderId FK
        string FromStatus
        string ToStatus
        string Actor "Buyer, Seller, Admin, System"
        string ActorId
        string Note
        datetime At
    }
    Payments {
        int Id PK
        int OrderGroupId FK
        string Method
        string TxnRef UK
        bigint Amount
        string Status "Pending, Succeeded, Failed"
        string TransactionNo
        string RawResponse "phản hồi gốc của cổng"
    }
    FeeVersions {
        int Id PK
        datetime EffectiveFrom
        decimal DefaultCommissionPercent
        decimal PaymentFeePercent
        string CreatedBy
    }
    CategoryCommissions {
        int FeeVersionId PK, FK
        int CategoryId PK, FK
        decimal Percent
    }
```

| Bảng | Ràng buộc đáng chú ý |
|---|---|
| `CartItems` | Duy nhất `(BuyerId, SkuId)`: thêm lại cùng SKU thì cộng số lượng |
| `OrderGroups`, `Orders` | `Code` duy nhất. Địa chỉ, giá, mức phí được chép vào đơn lúc đặt nên đổi về sau không ảnh hưởng đơn cũ |
| `OrderItems` | CHECK `Quantity > 0` |
| `Payments` | `TxnRef` duy nhất, mỗi giao dịch chỉ được xử lý 1 lần |

## 5. Vận chuyển, đổi trả, ví và chi trả

```mermaid
erDiagram
    Orders ||--o| Shipments : "OrderId, Cascade"
    Shipments ||--o{ ShipmentEvents : "ShipmentId, Cascade"
    Orders ||--o| ReturnRequests : "OrderId, Cascade"
    AspNetUsers ||--o{ ReturnRequests : "BuyerId, Restrict"
    AspNetUsers ||--o{ ReturnRequests : "SellerId, Restrict"
    AspNetUsers |o--o{ ReturnRequests : "AdminId, Restrict"
    AspNetUsers ||--o| SellerWallets : "SellerId, Restrict"
    AspNetUsers ||--o{ LedgerEntries : "SellerId, Restrict"
    Orders |o--o{ LedgerEntries : "OrderId, Restrict"
    Payouts |o--o{ LedgerEntries : "PayoutId, Restrict"
    AspNetUsers ||--o{ Payouts : "SellerId, Restrict"
    AspNetUsers |o--o{ Payouts : "ApprovedBy, Restrict"
    Shipments {
        int Id PK
        int OrderId FK, UK
        string TrackingCode UK
        string CarrierName
        bigint CodAmount
        string Status "Created, InTransit, Delivered, Cancelled"
        datetime DeliveredAt
    }
    ShipmentEvents {
        int Id PK
        int ShipmentId FK
        string Status
        string Actor
        string Note
        datetime At
    }
    ReturnRequests {
        int Id PK
        int OrderId FK, UK
        string BuyerId FK
        string SellerId FK
        bool IsEbookComplaint
        string ReasonCategory
        string Reason
        string EvidenceImagePaths "ảnh lưu ngoài wwwroot"
        string Status "PendingSeller, SellerRejected, ApprovedRefund, AdminRejected"
        bigint RefundAmount
        string SellerResponseNote
        string AdminId FK
        string AdminDecision "BuyerWins, SellerWins"
        int Version "chống ghi đè"
    }
    SellerWallets {
        string SellerId PK, FK
        bigint AvailableBalance
        bigint TotalEarned
        bigint TotalWithdrawn
        int Version "chống ghi đè"
    }
    LedgerEntries {
        int Id PK
        string SellerId FK
        int OrderId FK
        int PayoutId FK
        string Type "Revenue, CommissionFee, PaymentFee, Refund, Payout"
        bigint Amount "có dấu"
        bigint BalanceAfter
        string IdempotencyKey UK
        datetime CreatedAt
    }
    Payouts {
        int Id PK
        string SellerId FK
        bigint Amount
        string Status "Pending, Paid, Rejected"
        string BankAccountInfo
        string ApprovedBy FK
        string RejectionReason
        datetime RequestedAt
        datetime ProcessedAt
        int Version "chống ghi đè"
    }
```

| Bảng | Ràng buộc đáng chú ý |
|---|---|
| `Shipments` | `OrderId`, `TrackingCode` duy nhất. Đơn ebook không có vận đơn |
| `ReturnRequests` | `OrderId` duy nhất: mỗi đơn con chỉ có 1 yêu cầu đổi trả |
| `SellerWallets` | Khóa chính là `SellerId`. CHECK `AvailableBalance >= 0` |
| `LedgerEntries` | `IdempotencyKey` duy nhất, chống ghi trùng theo đơn hoặc yêu cầu rút tiền. Không sửa, không xóa sau khi ghi |
| `Payouts` | CHECK `Amount > 0` |

## 6. Khác với mô hình khái niệm (requirement mục 9)

| Requirement | Trong database | Lý do |
|---|---|---|
| Product thuộc Shop | `Products.SellerId`, `Orders.SellerId` trỏ tới `AspNetUsers`; `Shops` nối 1-1 qua `OwnerId` | Mỗi tài khoản chỉ có 1 shop, dùng chung mã seller cho mọi module |
| % hoa hồng nằm trong Category | Bảng `CategoryCommissions` theo từng `FeeVersions` | Giữ lịch sử để đơn cũ tra được mức phí đã áp |
| SKU có giá gốc | Chỉ có `Price` | Chưa làm phần giá gốc |
| SKU phân biệt bìa mềm, bìa cứng, ebook | `Format` có `Physical`, `Ebook`; bìa mềm hay bìa cứng ghi ở `Name` | |
| Review gắn với SKU | Gắn với sản phẩm trong đơn | Theo BR-13: 1 lần/sản phẩm/đơn |
| (không nêu) | `Addresses`, `Notifications`, `CartItems`, `OrderEvents`, `StaticPages` | Cần cho BUY-09, BUY-13, BUY-07, BUY-10, ADM-09 |
