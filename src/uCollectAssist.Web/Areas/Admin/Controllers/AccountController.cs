using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Security;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

[Area("Admin")]
[AllowAnonymous]
public sealed class AccountController(Database db) : Controller
{
    [HttpGet("/admin/login")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeReturnUrl(returnUrl));
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("/admin/login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = db.GetUser(model.Username.Trim());
        if (user is null || !PasswordHasher.Verify(model.Password, user.PasswordHash))
        {
            // Same message for unknown user and wrong password.
            ModelState.AddModelError("", "Invalid username or password.");
            return View(model);
        }

        db.SetLastLogin(user.Id);
        await SignInAsync(user);
        return LocalRedirect(SafeReturnUrl(model.ReturnUrl));
    }

    [HttpPost("/admin/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/admin/login");
    }

    /// <summary>Creates the first admin account. Only available while there are no admin users.</summary>
    [HttpGet("/admin/setup")]
    public IActionResult Setup() => db.CountUsers() > 0 ? Redirect("/admin/login") : View(new SetupViewModel());

    [HttpPost("/admin/setup")]
    public async Task<IActionResult> Setup(SetupViewModel model)
    {
        if (db.CountUsers() > 0) return Redirect("/admin/login");
        if (!ModelState.IsValid) return View(model);

        var id = db.AddUser(model.Username.Trim(), PasswordHasher.Hash(model.Password));
        await SignInAsync(db.GetUser(id)!);
        return Redirect("/admin");
    }

    private Task SignInAsync(AdminUser user)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Username)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }

    private string SafeReturnUrl(string? url) =>
        !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) && url.StartsWith("/admin", StringComparison.OrdinalIgnoreCase) ? url : "/admin";
}
