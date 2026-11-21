using Microsoft.AspNetCore.Identity;
using BookHaven.Web.Models.Accounts;

namespace BookHaven.Web.Data;

public static class AdminBootstrap
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Buyer", "Seller", "Admin" })
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)));
        var password = configuration["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(password)) return;
        var email = configuration["BootstrapAdmin:Email"];
        if (string.IsNullOrWhiteSpace(email)) throw new InvalidOperationException("Thiếu BootstrapAdmin:Email.");
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        // Never promote an existing self-registered account through bootstrap configuration.
        if (user is not null)
        {
            if (!await users.IsInRoleAsync(user, "Admin"))
                throw new InvalidOperationException("Email bootstrap đã được tài khoản khác sử dụng.");
            return;
        }
        user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        Check(await users.CreateAsync(user, password));
        Check(await users.AddToRoleAsync(user, "Admin"));
    }
    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(x => x.Description)));
    }
}
