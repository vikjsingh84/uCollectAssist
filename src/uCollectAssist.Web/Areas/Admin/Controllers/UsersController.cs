using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Security;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class UsersController(Database db) : AdminControllerBase
{
    public IActionResult Index() =>
        View(new UsersViewModel { Users = db.GetUsers(), CurrentUser = User.Identity?.Name ?? "" });

    [HttpPost]
    public IActionResult Create(string username, string password)
    {
        username = username?.Trim() ?? "";
        if (username.Length is < 3 or > 50) return Fail("Username must be 3 to 50 characters.");
        if (PasswordHasher.Validate(password) is { } error) return Fail(error);
        if (db.GetUser(username) is not null) return Fail($"The user \"{username}\" already exists.");

        db.AddUser(username, PasswordHasher.Hash(password));
        Flash($"User \"{username}\" added.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult ChangePassword(long id, string password)
    {
        if (db.GetUser(id) is not { } user) return NotFound();
        if (PasswordHasher.Validate(password) is { } error) return Fail(error);

        db.SetPassword(id, PasswordHasher.Hash(password));
        Flash($"Password changed for \"{user.Username}\".");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Delete(long id)
    {
        if (db.GetUser(id) is not { } user) return NotFound();
        if (id == CurrentUserId) return Fail("You cannot delete the account you are signed in with.");
        if (db.CountUsers() <= 1) return Fail("The last admin account cannot be deleted.");

        db.DeleteUser(id);
        Flash($"User \"{user.Username}\" deleted.");
        return RedirectToAction(nameof(Index));
    }

    private RedirectToActionResult Fail(string message)
    {
        Flash(message, error: true);
        return RedirectToAction(nameof(Index));
    }
}
