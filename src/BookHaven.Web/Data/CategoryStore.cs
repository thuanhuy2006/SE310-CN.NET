using System.Data;
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

public class CategoryStore(ApplicationDbContext db)
{
    public async Task SaveAsync(CategoryForm form)
    {
        var name = (form.Name ?? "").Trim().Normalize();
        if (name.Length is < 1 or > 100)
            throw new ValidationException("Tên thể loại phải có từ 1 đến 100 ký tự.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var category = form.Id == 0 ? new Category() : await db.Categories.FindAsync(form.Id)
            ?? throw new ValidationException("Thể loại không còn tồn tại.");
        if (form.Id != 0 && category.Version != form.Version)
            throw new ValidationException("Dữ liệu đã thay đổi. Tải lại trang trước khi sửa.");
        if (form.ParentId is int parentId)
        {
            var parent = await db.Categories.AsNoTracking().SingleOrDefaultAsync(x => x.Id == parentId);
            if (parent is null || parent.ParentId is not null || parentId == form.Id)
                throw new ValidationException("Chỉ được chọn thể loại cấp 1 làm cha.");
            if (form.Id != 0 && await db.Categories.AnyAsync(x => x.ParentId == form.Id))
                throw new ValidationException("Thể loại đang có mục con; không thể chuyển xuống cấp 2.");
        }
        var normalized = name.ToUpperInvariant();
        if (await db.Categories.AnyAsync(x => x.Id != form.Id && x.ParentId == form.ParentId && x.NormalizedName == normalized))
            throw new ValidationException("Tên thể loại đã tồn tại trong cùng cấp cha.");

        category.Name = name;
        category.NormalizedName = normalized;
        category.ParentId = form.ParentId;
        category.Version++;
        if (form.Id == 0) db.Categories.Add(category);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeleteAsync(int id, int version)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var category = await db.Categories.FindAsync(id)
            ?? throw new ValidationException("Thể loại không còn tồn tại.");
        if (category.Version != version)
            throw new ValidationException("Dữ liệu đã thay đổi. Tải lại trang trước khi xóa.");
        if (await db.Categories.AnyAsync(x => x.ParentId == id))
            throw new ValidationException("Xóa hoặc chuyển các thể loại con trước.");
        db.Categories.Remove(category);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
