using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Models;

public class Category
{
    public int Id { get; set; }
    [Required, StringLength(100)]
    public string Name { get; set; } = "";
    [Required, StringLength(100)]
    public string NormalizedName { get; set; } = "";
    public int? ParentId { get; set; }
    public int Version { get; set; }
}

public class CategoryForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tên thể loại."), StringLength(100)]
    [Display(Name = "Tên thể loại")]
    public string Name { get; set; } = "";
    [Display(Name = "Thể loại cha")]
    public int? ParentId { get; set; }
    public int Version { get; set; }
}
