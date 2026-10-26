# Farmsley

A beef farm management app for the family farm, built with ASP.NET Core Blazor (.NET 10), EF Core and SQLite.

## Features (v0)

- **Herd registry**: tag, name, sex/class, breed, birth date, dam/sire, status
- **Paddocks & movements**: paddock list with headcount and stocking rate, single or bulk moves with full movement history
- **Health & treatments**: vaccinations, drenches, treatments and vet visits for one animal or a whole paddock, with meat withholding periods tracked on the dashboard

## Running locally

```sh
cd src/Farmsley.Web
dotnet run
```

The SQLite database (`Data/app.db`) is created and migrated automatically on startup.

## Accounts

There is no public sign-up. Accounts listed under `Seed:Users` in configuration are created on startup, and admins add everyone else from the **Users** page (which also handles password resets, since no email is sent yet).

Keep seed passwords out of the repo: use `dotnet user-secrets` locally, or environment variables on the server:

```
Seed__Users__0__Email=you@example.com
Seed__Users__0__Password=<temporary password>
Seed__Users__0__Admin=true
```

## Changing the data model

```sh
dotnet tool restore
cd src/Farmsley.Web
dotnet ef migrations add <Name> -o Data/Migrations
```

## Layout

- `src/Farmsley.Web/Domain`: entities (Animal, Paddock, Movement, HealthRecord)
- `src/Farmsley.Web/Data`: EF Core DbContext and migrations
- `src/Farmsley.Web/Services`: herd operations (moves, withholding)
- `src/Farmsley.Web/Components/Pages`: Blazor pages
