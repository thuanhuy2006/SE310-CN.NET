-- Read-only checks for a freshly seeded BookHaven database.
USE [$(SourceDb)];
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM Products) < $(BookCount)
    OR (SELECT COUNT(*) FROM Shops WHERE Status = 'Approved') < 10
    OR (SELECT COUNT(DISTINCT Status) FROM Orders) < 5
    OR (SELECT COUNT(*) FROM Orders) < 22
    OR NOT EXISTS (SELECT 1 FROM OrderGroups WHERE Code = 'DEMO-EBOOK-1')
    OR EXISTS (SELECT 1 FROM Products p WHERE p.NormalizedTitle = ''
        OR NOT EXISTS (SELECT 1 FROM Skus s WHERE s.ProductId = p.Id))
    OR EXISTS (SELECT 1 FROM Skus s WHERE s.Format = 'Ebook'
        AND NOT EXISTS (SELECT 1 FROM EbookFiles f WHERE f.SkuId = s.Id))
    OR (SELECT COUNT(*) FROM Products WHERE ModerationStatus = 'Pending') < 3
    OR EXISTS (SELECT 1 FROM Orders o WHERE o.Total <> o.ItemsTotal + o.ShippingFee
        OR o.ItemsTotal <> ISNULL((SELECT SUM(i.LineTotal) FROM OrderItems i WHERE i.OrderId = o.Id), -1))
    THROW 51003, 'Unexpected demo data. Check books, shops, orders, order totals, ebook files and pending books.', 1;
SELECT DB_NAME() AS DbName, (SELECT COUNT(*) FROM AspNetUsers) AS Users,
    (SELECT COUNT(*) FROM Shops) AS Shops, (SELECT COUNT(*) FROM Products) AS Books,
    (SELECT COUNT(*) FROM Skus) AS Skus, (SELECT COUNT(*) FROM Orders) AS Orders,
    (SELECT COUNT(*) FROM Shipments) AS Shipments,
    (SELECT COUNT(*) FROM EbookFiles) AS EbookFiles,
    (SELECT COUNT(*) FROM Products WHERE ModerationStatus = 'Pending') AS PendingBooks;
SELECT Status, COUNT(*) AS Orders, SUM(Total) AS TotalVND FROM Orders GROUP BY Status;
