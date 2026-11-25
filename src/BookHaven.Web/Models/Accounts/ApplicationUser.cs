using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace BookHaven.Web.Models.Accounts;

public class ApplicationUser : IdentityUser
{
    [StringLength(100)]
    public string FullName { get; set; } = "";
}