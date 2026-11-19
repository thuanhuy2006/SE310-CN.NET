using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
await using var db = new ApplicationDbContext(options);
await db.Database.EnsureCreatedAsync();
var store = new CategoryStore(db);
var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
async Task Reject(Func<Task> action)
{
    try { await action(); }
    catch (ValidationException) { checks++; return; }
    throw new Exception("Expected validation rejection.");
}
await store.SaveAsync(new() { Name = "  Văn học  " });
var root = await db.Categories.SingleAsync();
Check(root.Name == "Văn học", "Trim input");
await Reject(() => store.SaveAsync(new() { Name = "văn học" }));
await Reject(() => store.SaveAsync(new() { Name = " " }));
await Reject(() => store.SaveAsync(new() { Name = new string('a', 101) }));
await Reject(() => store.SaveAsync(new() { Name = "Invalid parent", ParentId = 9999 }));
await store.SaveAsync(new() { Name = "Tiểu thuyết", ParentId = root.Id });
var child = await db.Categories.SingleAsync(x => x.ParentId != null);
await Reject(() => store.SaveAsync(new() { Name = "Cấp 3", ParentId = child.Id }));
await Reject(() => store.SaveAsync(new() { Id = root.Id, Name = root.Name, ParentId = root.Id, Version = root.Version }));
await store.SaveAsync(new() { Name = "Khoa học" });
var other = await db.Categories.SingleAsync(x => x.Name == "Khoa học");
await Reject(() => store.SaveAsync(new() { Id = root.Id, Name = root.Name, ParentId = other.Id, Version = root.Version }));
await Reject(() => store.DeleteAsync(root.Id, root.Version));
await store.SaveAsync(new() { Id = child.Id, Name = "Truyện dài", ParentId = root.Id, Version = child.Version });
Check(child.Name == "Truyện dài", "Rename child");
await Reject(() => store.SaveAsync(new() { Id = child.Id, Name = "Stale", ParentId = root.Id, Version = 1 }));
await Reject(() => store.DeleteAsync(child.Id, 1));
await store.SaveAsync(new() { Id = child.Id, Name = child.Name, ParentId = other.Id, Version = child.Version });
Check(child.ParentId == other.Id, "Move child to another root");
await store.DeleteAsync(root.Id, root.Version);
Check(!await db.Categories.AnyAsync(x => x.Id == root.Id), "Delete unused root");
await store.DeleteAsync(child.Id, child.Version);
await store.DeleteAsync(other.Id, other.Version);
Check(await db.Categories.CountAsync() == 0, "Delete leaf and parent");
Console.WriteLine($"PASS: {checks} category checks (SQLite relational database).");
