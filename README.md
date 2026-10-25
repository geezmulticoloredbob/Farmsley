# Farm Manager

A beef farm management app for the family farm, built with ASP.NET Core Blazor (.NET 10), EF Core and SQLite.

## Features (v0)

- **Herd registry**: tag, name, sex/class, breed, birth date, dam/sire, status
- **Paddocks & movements**: paddock list with headcount and stocking rate, single or bulk moves with full movement history
- **Health & treatments**: vaccinations, drenches, treatments and vet visits for one animal or a whole paddock, with meat withholding periods tracked on the dashboard

## Running locally

```sh
cd src/FarmManagement.Web
dotnet run
```

The SQLite database (`Data/app.db`) is created and migrated automatically on startup. Register an account, then use the confirmation link shown on screen (no email is sent in development).

## Changing the data model

```sh
dotnet tool restore
cd src/FarmManagement.Web
dotnet ef migrations add <Name> -o Data/Migrations
```

## Layout

- `src/FarmManagement.Web/Domain`: entities (Animal, Paddock, Movement, HealthRecord)
- `src/FarmManagement.Web/Data`: EF Core DbContext and migrations
- `src/FarmManagement.Web/Services`: herd operations (moves, withholding)
- `src/FarmManagement.Web/Components/Pages`: Blazor pages
