# Test Cases — Chua Hardware Shop

## Phase 0 – Setup

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P0-01 | Solution builds | Open `ChuaHardwareShop.sln`, Build > Rebuild Solution | 0 errors, 0 warnings | Pass |
| P0-02 | Packages restore | Delete `src/ChuaHardwareShop/obj`, then build | MySqlConnector, BCrypt.Net-Next, ReaLTaiizor and ReportViewer are restored | Pass |
| P0-03 | MySQL stopped | Stop MySQL in XAMPP, run the app | Message: "Cannot connect to the database. Start MySQL in XAMPP Control Panel…", then the app closes | Pass |
| P0-04 | Database not imported | Start MySQL without importing `01_schema.sql`, run the app | Message says the `chua_hardware_shop` database was not found and to import the SQL files; the app closes | Pass |
| P0-05 | Connection OK | Start MySQL, import the database (Phase 1), run the app | Message: "Connected to the database." | Pass (checked against an existing database) |
