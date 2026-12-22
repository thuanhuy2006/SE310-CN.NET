#nullable disable
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BookHaven.Web.Areas.Identity.Pages.Account;

public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<LoginModel> _logger;

    public LoginModel(SignInManager<ApplicationUser> signInManager, ILogger<LoginModel> logger)
    {
        _signInManager = signInManager;
        _logger = logger;
    }

    [BindProperty]
    public InputModel Input { get; set; }

    public string ReturnUrl { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
        [DataType(DataType.Password)]
        [Display(Name = "Mật khẩu")]
        public string Password { get; set; }

        [Display(Name = "Ghi nhớ đăng nhập")]
        public bool RememberMe { get; set; }
    }

    /// <summary>returnUrl trỏ ra trang ngoài (hoặc bỏ trống) thì về trang chủ, vì LocalRedirect sẽ báo lỗi.</summary>
    private string LocalOrHome(string returnUrl) => Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");

    public async Task OnGetAsync(string returnUrl = null)
    {
        ReturnUrl = LocalOrHome(returnUrl);
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
    }

    public async Task<IActionResult> OnPostAsync(string returnUrl = null)
    {
        returnUrl = LocalOrHome(returnUrl);
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid) return Page();

        // lockoutOnFailure: true → sai 5 lần sẽ khóa 5 phút (NFR-06)
        var result = await _signInManager.PasswordSignInAsync(
            Input.Email, Input.Password, Input.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            _logger.LogInformation("Đăng nhập thành công.");
            return LocalRedirect(returnUrl);
        }
        if (result.IsLockedOut)
        {
            _logger.LogWarning("Một tài khoản bị khóa tạm thời do đăng nhập sai nhiều lần.");
            return RedirectToPage("./Lockout");
        }

        ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không đúng.");
        return Page();
    }
}