# Chua Hardware Shop

POS, Inventory, Procurement and Admin system for E.G. Chua Hardware, Aparri, Cagayan.
VB.NET Windows Forms (.NET Framework 4.8) with a MySQL database run by XAMPP.

`Plan.md` is the full system plan and the source of truth.

## Requirements

- Windows 10 or 11
- [XAMPP](https://www.apachefriends.org/) (includes MySQL/MariaDB and phpMyAdmin)
- Visual Studio 2022 (Community is fine) with the **.NET desktop development** workload
- .NET Framework 4.8 (already part of Windows 10/11)

## Setup

1. **Install XAMPP.** Use the default folder `C:\xampp`.
2. **Start MySQL.** Open *XAMPP Control Panel* and click **Start** next to **MySQL**.
   Also start **Apache** if you want to use phpMyAdmin.
3. **Import the database.**
   1. Open http://localhost/phpmyadmin in a browser.
   2. Click **Import**, choose `database/01_schema.sql`, and click **Import** (or **Go**).
      This creates the `chua_hardware_shop` database and its tables.
   3. Select the `chua_hardware_shop` database, click **Import** again, and import `database/02_seed.sql`.
   (These SQL files are added in Phase 1.)
4. **Open the solution.** Double-click `ChuaHardwareShop.sln` to open it in Visual Studio.
5. **Restore NuGet packages.** In Solution Explorer, right-click the solution and choose
   **Restore NuGet Packages**. Visual Studio also does this on the first build. You need an
   internet connection the first time.
6. **Run.** Press **F5**.

If MySQL is not running, the app shows *"Start MySQL in XAMPP Control Panel"* and closes.
If MySQL is running but the database was not imported, it tells you to import the SQL files.

## Database connection

The connection string is in `src/ChuaHardwareShop/App.config` under the name `ChuaDb`
(after a build it is in `ChuaHardwareShop.exe.config` next to the exe):

```
Server=localhost;Port=3306;Database=chua_hardware_shop;Uid=root;Pwd=;SslMode=None;AllowUserVariables=True;
```

XAMPP's default `root` user has no password. If you set one, or the database is on another PC
on the LAN, change `Server`, `Uid` and `Pwd` there. You don't need to rebuild.

## Packages

| Package | Used for |
|---|---|
| MySqlConnector | MySQL driver |
| BCrypt.Net-Next | Password and Admin PIN hashing |
| ReaLTaiizor | Modern UI controls |
| Microsoft.ReportingServices.ReportViewerControl.Winforms | RDLC reports |
| System.Windows.Forms.DataVisualization (built in) | Dashboard charts |

## Folder layout

```
database/        SQL scripts and backups/
docs/            user manual and test cases
src/ChuaHardwareShop/
  Core/          database connection, session, theme, helpers
  Controls/      reusable dashboard controls
  Models/        data classes
  Repositories/  SQL only
  Services/      business rules and transactions
  Forms/         Shared, Admin, POS, Inventory, Procurement screens
  Reports/       .rdlc report files
  Assets/Icons/  icons
```
