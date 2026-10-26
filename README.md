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

The SQLite database (`Data/app.db`) is created and migrated automatically on startup. Register an account, then use the confirmation link shown on screen (no email is sent in development).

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
