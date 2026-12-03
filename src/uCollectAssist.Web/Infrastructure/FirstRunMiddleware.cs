using uCollectAssist.Core.Data;

namespace uCollectAssist.Web.Infrastructure;

/// <summary>Until the first admin account exists, every /admin request goes to the setup page.</summary>
public sealed class FirstRunMiddleware(RequestDelegate next, Database db)
{
    private volatile bool _hasUsers;

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (!_hasUsers && path.StartsWithSegments("/admin") && !path.StartsWithSegments("/admin/setup"))
        {
            if (db.CountUsers() == 0)
            {
                context.Response.Redirect("/admin/setup");
                return;
            }
            _hasUsers = true;
        }
        await next(context);
    }
}
