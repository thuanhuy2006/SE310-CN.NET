using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BookHaven.Web.Areas.Identity.Pages.Account.Manage;

/// <summary>BUY-01: người dùng xem và sửa họ tên, số điện thoại của mình.</summary>
[Authorize]
public class ManageIndexModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) : PageModel
{
    public string? Email { get; private set; }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public class InputModel
    {
        [Required(ErrorMessage = "Vui lòng nhập họ tên."), StringLength(100, ErrorMessage = "Họ tên tối đa {1} ký tự.")]
        [Display(Name = "Họ tên")]
        public string FullName { get; set; } = "";

        [RegularExpression(@"^(0|\+84)\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ.")]
        [Display(Name = "Số điện thoại")]
        public string? PhoneNumber { get; set; }
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        Email = user.Email;
        Input = new InputModel { FullName = user.FullName, PhoneNumber = user.PhoneNumber };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        Email = user.Email;
        if (!ModelState.IsValid) return Page();

        user.FullName = Input.FullName.Trim();
        user.PhoneNumber = Input.PhoneNumber;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return Page();
        }
        await signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Đã lưu hồ sơ.";
        return RedirectToPage();
    }
}
