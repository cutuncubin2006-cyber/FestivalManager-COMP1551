# FestivalManager — COMP1551

**Music Festival Management System**  
**Platforms:** C# / .NET 8, Windows Forms and Console; **database:** MySQL Server 8.0.16+ (InnoDB).  
**Start here:** This is the single run guide for the submitted project. Commands below are for **Windows PowerShell**.

## 1. Files in this submission

```text
COMP1551_CW/
├── README.md                              (this guide)
├── databasescheme.sql                     (copy of Database/databasescheme.sql)
├── sampledata.sql                         (copy of Database/sampledata.sql)
├── Wireframe/                             (six WinForms wireframes)
├── Database/
│   ├── databasescheme.sql                 (recreates database; destructive)
│   ├── sampledata.sql                     (six example people)
│   ├── 002_optional_demo_expansion.sql    (optional synthetic records/tasks)
│   ├── verification_queries.sql
│   ├── verify_exact_role_tags_READ_ONLY.sql
│   ├── 001_operations_extensions.sql (task and audit tables)
│   └── 003_prune_orphan_lookups.sql   (optional data cleanup)
├── Diagrams/                              (UML, ERD and other diagrams)
└── Part3_Source/
    ├── FestivalManager.Desktop.sln        (Console, WinForms and Tests solution)
    ├── FestivalManager/                  (Console and shared domain/service/repository)
    │   ├── FestivalManager.csproj
    │   ├── Program.cs
    │   └── appsettings.example.json
    ├── FestivalManager.WinForms/         (Windows Forms UI)
    │   ├── FestivalManager.WinForms.csproj
    │   └── appsettings.example.json
    └── FestivalManager.Tests/            (21 C# verification cases)
        ├── FestivalManager.Tests.csproj
        └── Program.cs
```

The **Console** application is the Task 3 program. The **WinForms** interface is an additional desktop application. They share the person models, `FestivalService`, and MySQL person repository; WinForms adds task/audit features and Excel export. `FestivalManager.Desktop.sln` contains all three projects. Select the desired startup project or run the individual `.csproj` commands below.

## 2. Requirements

- Windows 10/11 (64-bit), **.NET 8 SDK** (`dotnet --version`), and Visual Studio 2022 with the **.NET desktop development** workload if using its IDE.
- **MySQL Server 8.0.16+**, running locally on port 3306 or on a reachable host. MySQL Workbench is useful for importing scripts and viewing results.
- Network access for the first NuGet restore (the source references `MySqlConnector` 2.6.2).

**Database compatibility:** These scripts and the documented setup target MySQL 8.0.16+. MariaDB/XAMPP compatibility has **not been tested** for this submission, so it is not claimed or used in the instructions below.

## 3. First-time database setup (recommended for an examiner)

Use a **new/disposable** MySQL instance or database. In **MySQL Workbench**, connect as a MySQL administrative user with permissions to create the database and tables. Run these three scripts, **in order**, using **File → Open SQL Script** and the execute button:

1. `Database/databasescheme.sql` — drops and recreates `festival_management` and its **eight core tables**.
2. `Database/sampledata.sql` — adds **six fictional people** and valid genre/category associations.
3. `Database/001_operations_extensions.sql` — creates the `festival_task` and `festival_audit_log` tables used by WinForms.

**Warning:** `databasescheme.sql` starts with `DROP DATABASE IF EXISTS festival_management`. Running it on an existing populated `festival_management` database **permanently replaces its contents**. Only run it in a new/disposable environment or after taking a verified backup.

### Create an application account

Still connected as a MySQL **administrative** user in Workbench, run the following SQL **after creating the database**. Replace the placeholder with a password chosen locally; do not put a real password in the submitted README or ZIP.

```sql
CREATE USER 'festival_app'@'localhost' IDENTIFIED BY 'CHOOSE_A_LOCAL_PASSWORD';
GRANT SELECT, INSERT, UPDATE, DELETE
ON festival_management.* TO 'festival_app'@'localhost';
```

This limited account is for **running the applications**. Use an administrative account, not `festival_app`, when installing or changing the schema. If `festival_app` already exists, manage its credentials/permissions instead of running `CREATE USER` again. A remote MySQL server may require an account defined for the correct connection host.

The starter database has **six** records, not the **25-person snapshot** shown in the separately captured coursework evidence. To try a larger demonstration dataset on a disposable database, `Database/002_optional_demo_expansion.sql` adds synthetic people/tasks after the migration; this is **optional**, and it should not be confused with the original captured snapshot. `003_prune_orphan_lookups.sql` is optional and not needed to run the programs.

## 4. Configure the database connection locally

From File Explorer, make a local copy of each example file and rename it to `appsettings.json`:

- Console: `Part3_Source/FestivalManager/appsettings.example.json` → `Part3_Source/FestivalManager/appsettings.json`.
- WinForms: `Part3_Source/FestivalManager.WinForms/appsettings.example.json` → `Part3_Source/FestivalManager.WinForms/appsettings.json`.

Edit **your local copies only**. Example (replace the placeholder with the account password you set in MySQL):

```json
{
  "Database": {
    "ConnectionString": "Server=localhost;Port=3306;Database=festival_management;User ID=festival_app;Password=CHOOSE_A_LOCAL_PASSWORD;SslMode=Preferred;"
  }
}
```

The applications also accept the `FESTIVAL_DB_CONNECTION` environment variable, which **overrides** the JSON configuration. Keep real `appsettings.json` files and credentials **outside the submission ZIP**; `appsettings.example.json` files contain placeholders only.

## 5. Run Task 3 — Console application

Open **PowerShell** inside `COMP1551_CW/Part3_Source/` (or navigate to that directory), then run:

```powershell
dotnet restore .\FestivalManager\FestivalManager.csproj
dotnet run --project .\FestivalManager\FestivalManager.csproj
```

On successful connection, the Console application displays its menu. The program uses `ConsoleView → FestivalController → FestivalService → IPersonRepository / MySqlPersonRepository` for people management, role filtering, search, editing/deletion, costs, and CSV export.

## 6. Run WinForms

**Visual Studio:** open `Part3_Source/FestivalManager.Desktop.sln`, select `FestivalManager.WinForms` as the startup project, then **Build → Rebuild Solution** and press **F5**.

**Or use PowerShell** from `Part3_Source/`:

```powershell
dotnet restore .\FestivalManager.WinForms\FestivalManager.WinForms.csproj
dotnet run --project .\FestivalManager.WinForms\FestivalManager.WinForms.csproj
```

WinForms provides **Overview, People, Tasks & Schedule, Finance, Activity Log, Briefing, and Guide**. The task and audit pages require the two tables created by `001_operations_extensions.sql`. Excel reports are exported from the current data.

## 7. Run the 21 automated C# checks

In PowerShell, from `Part3_Source/`:

```powershell
dotnet run --project .\FestivalManager.Tests\FestivalManager.Tests.csproj
```

If PowerShell is already inside `FestivalManager.Tests/`, simply run `dotnet run`. This source includes `FestivalManager.Tests/Program.cs` as the test runner. The documented run on **25 November 2026** printed **`Result: 21/21 passed.`**; actual results on a different machine should be checked rather than assumed. These tests use an in-memory repository substitute and **do not require live MySQL**.

## 8. Verify role-tag associations in MySQL (read-only)

After the database is installed and sample data exists, open and execute `Database/verify_exact_role_tags_READ_ONLY.sql` using MySQL Workbench. It issues **three read-only SELECT queries**:

- Query 1: Overall counts and violation totals.
- Query 2: Performer records whose number of distinct linked genres is **not exactly two**.
- Query 3: Vendor records whose number of distinct linked product categories is **not exactly three**.

**Summary violation totals equal zero and both detail grids empty** means the script detected no violations in the data at that moment. These checks do not modify data or enforce future changes. The application also validates exact 2/3 counts during person Add/Edit; MySQL foreign keys alone do not enforce that cross-row rule.

## 9. Console integration verification (run locally)

Use a disposable database or unique test contacts. Do not run the destructive schema against your existing evidence database. Capture actual terminal output after each operation; keep IDs and contact details fictional.

| Test | Menu action | Expected result |
|---|---|---|
| CT01 | 1: add Performer with two comma-separated genres | Saved with generated PersonID |
| CT02 | 1: reuse an existing email | Rejected; record count unchanged |
| CT03 | 2 then 3: list all and filter by role | Correct matching records |
| CT04 | 4: edit existing ID, then unknown ID | Update persists; unknown ID handled |
| CT05 | 5: cancel then confirm deletion of a disposable record | Cancellation retains it; confirmation removes it |
| CT06 | 0, restart and list | Saved records remain available |
| CT07 | 9: export CSV to a writable local path | CSV file created |
| CT08 | 1: incorrect tag count or invalid Crew hours | Rejected; no invalid record stored |
| CT09 | 6, 7, 8: search, sort and cost summary | Correct matches, order and separate cost units |

The existing screenshots and 21/21 result describe the earlier captured run, not a new test of this revised archive. Rebuild all projects, rerun the tests and verify the Console with MySQL before submission.

The final revision uses a plain `ArgumentException` for invalid Crew hours and a final Controller exception boundary that reports a generic error and exits safely. The existing Crew schedule atomicity test also checks the exact validation message.

## 10. Troubleshooting

| Symptom | Check |
|---|---|
| `dotnet` not found | Install the .NET 8 SDK; restart the terminal; run `dotnet --info`. |
| NuGet restore fails | Check Internet/NuGet access and retry `dotnet restore`. |
| Database connection fails | Confirm MySQL is running, port/host and `festival_app` credentials match, and `festival_management` exists. Check `FESTIVAL_DB_CONNECTION` if set. |
| Missing configuration | Put `appsettings.json` next to the appropriate project's `.csproj`, with the `Database.ConnectionString` key. |
| Task or audit page unavailable | Verify `festival_task` and `festival_audit_log` were created by migration 001. |
| `CS5001` on Tests | Check `FestivalManager.Tests/Program.cs` is present, and run the correct `.csproj`. |
| Wrong project starts | Select the required startup project in Visual Studio or use the individual commands above. |

---

*This README describes the files and commands included in the submission. No actual database credentials are distributed.*
