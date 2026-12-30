using Microsoft.AspNetCore.Authentication.Cookies;

namespace Farmsley.Web.Components.Account;

public static class PasskeyRememberMe
{
    private static readonly object Key = new();

    public static void Request(HttpContext http, bool rememberMe) => http.Items[Key] = rememberMe;

    public static Task ApplyAsync(CookieSigningInContext context)
    {
        if (context.HttpContext.Items[Key] is true)
        {
            context.Properties.IsPersistent = true;
        }
        return Task.CompletedTask;
    }
}
