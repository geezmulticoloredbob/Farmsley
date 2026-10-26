using Microsoft.AspNetCore.Identity;

namespace Farmsley.Web.Data;

/// <summary>
/// Creates the Admin role and any accounts listed under "Seed:Users" in configuration.
/// Public registration is disabled, so this is how the first admin gets in.
/// Keep seed passwords in user secrets or environment variables, never in appsettings.json.
/// Accounts that already exist are left untouched.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(Roles.Admin))
        {
            await roleManager.CreateAsync(new IdentityRole(Roles.Admin));
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeeder));

        foreach (var seed in config.GetSection("Seed:Users").Get<List<SeedUser>>() ?? [])
        {
            if (await userManager.FindByEmailAsync(seed.Email) is not null) continue;

            var user = new ApplicationUser { UserName = seed.Email, Email = seed.Email, EmailConfirmed = true };
            var result = await userManager.CreateAsync(user, seed.Password);
            if (!result.Succeeded)
            {
                logger.LogError("Could not seed user {Email}: {Errors}", seed.Email, string.Join(" ", result.Errors.Select(e => e.Description)));
                continue;
            }

            if (seed.Admin)
            {
                await userManager.AddToRoleAsync(user, Roles.Admin);
            }
            logger.LogInformation("Seeded user {Email}", seed.Email);
        }
    }

    private sealed class SeedUser
    {
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public bool Admin { get; set; }
    }
}
