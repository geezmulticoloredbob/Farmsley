using System.Security.Claims;
using Farmsley.Web.Data;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Farmsley.Web.Components.Account;

public static class PasskeySignIn
{
    private static readonly object Key = new();

    public static void Request(HttpContext http, bool rememberMe) => http.Items[Key] = rememberMe;

    public static Task ApplyAsync(CookieSigningInContext context)
    {
        if (context.HttpContext.Items[Key] is not bool rememberMe || context.Principal?.Identity is not ClaimsIdentity identity)
        {
            return Task.CompletedTask;
        }
        if (rememberMe)
        {
            context.Properties.IsPersistent = true;
        }
        foreach (var claim in identity.FindAll(StrongSignIn.MethodClaim).ToList())
        {
            identity.RemoveClaim(claim);
        }
        identity.AddClaim(new Claim(StrongSignIn.MethodClaim, StrongSignIn.Passkey));
        return Task.CompletedTask;
    }
}
