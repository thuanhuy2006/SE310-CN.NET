using BookHaven.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Tests;

/// <summary>SQLite in-memory: có ràng buộc quan hệ thật (unique index, check constraint, transaction).</summary>
public sealed class SqliteDb : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    public ApplicationDbContext Db { get; }

    public SqliteDb()
    {
        connection.Open();
        Db = NewContext();
        Db.Database.EnsureCreated();
    }

    /// <summary>Context mới trên cùng database, để kiểm tra dữ liệu đã thật sự lưu.</summary>
    public ApplicationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options);

    public void Dispose()
    {
        Db.Dispose();
        connection.Dispose();
    }
}
