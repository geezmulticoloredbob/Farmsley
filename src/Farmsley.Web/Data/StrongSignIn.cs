using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Farmsley.Web.Data;

public static class StrongSignIn
{
    public const string AdminPolicy = "AdminWithStrongSignIn";
    public const string MethodClaim = "amr";
    public const string Passkey = "passkey";
    public const string TwoStep = "mfa";

    public static bool Has(ClaimsPrincipal user) => user.FindAll(MethodClaim).Any(c => c.Value is Passkey or TwoStep);

    public static void AddAdminPolicy(AuthorizationOptions options) =>
        options.AddPolicy(AdminPolicy, policy => policy.RequireRole(Roles.Admin).RequireClaim(MethodClaim, Passkey, TwoStep));

    public static Task KeepMethodAsync(SecurityStampRefreshingPrincipalContext context)
    {
        if (context.NewPrincipal?.Identity is ClaimsIdentity identity && !identity.HasClaim(c => c.Type == MethodClaim))
        {
            foreach (var claim in context.CurrentPrincipal?.FindAll(MethodClaim) ?? [])
            {
                identity.AddClaim(new Claim(claim.Type, claim.Value));
            }
        }
        return Task.CompletedTask;
    }
}
