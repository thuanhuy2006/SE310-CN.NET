using BookHaven.Web.Models;
using BookHaven.Web.Services.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace BookHaven.Tests;

public class SellerIncomeCalculatorTests
{
    [Theory]
    // giá trị hàng, %HH, %TT, hoa hồng, phí TT, thu nhập
    [InlineData(200_000, 5, 2, 10_000, 4_000, 186_000)]
    [InlineData(150_000, 0, 0, 0, 0, 150_000)]          // miễn phí giai đoạn đầu
    [InlineData(99_999, 5.5, 1.5, 5_500, 1_500, 92_999)] // 5499.945 → 5500; 1499.985 → 1500
    [InlineData(10_010, 5, 0, 501, 0, 9_509)]           // 500.5 → 501 (AwayFromZero)
    [InlineData(0, 8, 3, 0, 0, 0)]
    public void Calculates_income_with_rounding(decimal goods, decimal commissionPct, decimal feePct,
        decimal commission, decimal fee, decimal net)
    {
        var income = SellerIncomeCalculator.Calculate(goods, commissionPct, feePct);
        Assert.Equal(new SellerIncome(goods, commission, fee, net), income);
        Assert.Equal(goods, income.Net + income.Commission + income.PaymentFee);
    }

    [Theory]
    [InlineData(-1, 5, 2)]
    [InlineData(1000.5, 5, 2)]
    [InlineData(1000, -1, 2)]
    [InlineData(1000, 5, 101)]
    [InlineData(1000, 60, 50)]
    public void Rejects_invalid_input(decimal goods, decimal commissionPct, decimal feePct) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SellerIncomeCalculator.Calculate(goods, commissionPct, feePct));
}

public class SellerWalletServiceTests
{
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Credit_writes_balanced_ledger_and_updates_wallet()
    {
        using var sqlite = new SqliteDb();
        var service = new SellerWalletService(sqlite.Db, clock);

        var income = await service.CreditCompletedOrderAsync(shopId: 7, orderId: 100, 200_000, 5, 2);

        Assert.Equal(186_000, income.Net);
        await using var check = sqlite.NewContext();
        var entries = await check.LedgerEntries.Where(x => x.OrderId == 100).ToListAsync();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, e => Assert.Equal(LedgerAccount.PlatformEscrow, e.DebitAccount));
        Assert.Equal(200_000, entries.Sum(e => e.Amount));
        Assert.Equal(10_000, entries.Single(e => e.CreditAccount == LedgerAccount.CommissionRevenue).Amount);
        Assert.Equal(4_000, entries.Single(e => e.CreditAccount == LedgerAccount.PaymentFeeRevenue).Amount);
        Assert.Equal(186_000, (await check.SellerWallets.SingleAsync(x => x.ShopId == 7)).AvailableBalance);
        Assert.True(await new SellerWalletService(check, clock).IsWalletConsistentAsync(7));
    }

    [Fact]
    public async Task Credit_is_idempotent_per_order()
    {
        using var sqlite = new SqliteDb();
        var service = new SellerWalletService(sqlite.Db, clock);

        await service.CreditCompletedOrderAsync(7, 100, 200_000, 5, 2);
        await service.CreditCompletedOrderAsync(7, 100, 200_000, 5, 2);
        await service.CreditCompletedOrderAsync(7, 101, 50_000, 5, 2);

        Assert.Equal(186_000 + 46_500, await service.GetAvailableBalanceAsync(7));
        Assert.Equal(6, await sqlite.Db.LedgerEntries.CountAsync());
        Assert.True(await service.IsWalletConsistentAsync(7));
    }

    [Fact]
    public async Task Zero_fee_entries_are_skipped()
    {
        using var sqlite = new SqliteDb();
        var service = new SellerWalletService(sqlite.Db, clock);

        await service.CreditCompletedOrderAsync(3, 1, 120_000, 0, 0);

        var entry = Assert.Single(await sqlite.Db.LedgerEntries.ToListAsync());
        Assert.Equal(LedgerAccount.SellerPayable, entry.CreditAccount);
        Assert.Equal(120_000, entry.Amount);
    }

    [Fact]
    public async Task Wallets_are_separate_per_shop()
    {
        using var sqlite = new SqliteDb();
        var service = new SellerWalletService(sqlite.Db, clock);

        await service.CreditCompletedOrderAsync(1, 10, 100_000, 5, 0);
        await service.CreditCompletedOrderAsync(2, 11, 100_000, 8, 0);

        Assert.Equal(95_000, await service.GetAvailableBalanceAsync(1));
        Assert.Equal(92_000, await service.GetAvailableBalanceAsync(2));
        Assert.Equal(0, await service.GetAvailableBalanceAsync(3));
    }

    [Fact]
    public async Task Database_rejects_duplicate_ledger_key()
    {
        using var sqlite = new SqliteDb();
        LedgerEntry Entry(string key, decimal amount) => new()
        {
            DebitAccount = LedgerAccount.PlatformEscrow, CreditAccount = LedgerAccount.SellerPayable,
            Amount = amount, Type = LedgerEntryType.Adjustment, ShopId = 1, IdempotencyKey = key,
        };

        sqlite.Db.LedgerEntries.Add(Entry("k1", 1_000));
        await sqlite.Db.SaveChangesAsync();

        await using (var db = sqlite.NewContext())
        {
            db.LedgerEntries.Add(Entry("k1", 2_000));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        // CK_LedgerEntry_Amount ([Amount] > 0) chỉ kiểm tra được trên SQL Server: SQLite lưu decimal dạng TEXT.
    }
}
