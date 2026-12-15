# Database setup (phpMyAdmin)

The database files are in `database/`:

| File | What it does |
|---|---|
| `01_schema.sql` | **Drops** and recreates the `chua_hardware_shop` database with all its tables |
| `02_seed.sql` | Adds the users, settings, number series and sample data |

## Import steps

1. Open the **XAMPP Control Panel** and start **Apache** and **MySQL**.
2. Go to <http://localhost/phpmyadmin>.
3. Click the **server name** at the top of the left panel (do **not** select a database first).
4. Open the **Import** tab, choose `database/01_schema.sql`, leave the character set as `utf-8`, and click **Import** (or **Go**).
   You should see "Import has been successfully finished". `chua_hardware_shop` now appears on the left.
5. Stay on the server level, open **Import** again, choose `database/02_seed.sql`, and click **Import**.
6. Open `chua_hardware_shop` → `products` and check that there are 20 rows.

Command-line alternative (from the project folder):

```
C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 < database\01_schema.sql
C:\xampp\mysql\bin\mysql.exe -u root --default-character-set=utf8mb4 < database\02_seed.sql
```

> ⚠️ Running `01_schema.sql` again **deletes all data**. Back up first: Admin → Backup → **Back up now** (or the Export tab).

## Logins

| Username | Password | Role |
|---|---|---|
| `admin` | `admin123` | Admin, **change this password after the first login** |
| `cashier1` | `pass123` | Cashier |
| `clerk1` | `pass123` | Inventory Clerk |
| `procurement1` | `pass123` | Procurement Officer |

Admin PIN (approves sale voids in POS): `admin` = **1234**. Change it, together with the password, before the shop goes live: Admin → Users → select the Admin → **Admin PIN ▾ → Change PIN** (4–6 digits, not one repeated digit, different for every Admin). New Admins get their PIN the same way (**Set Admin PIN**); an Admin without a PIN shows "Not set" and cannot approve voids.

Receipt paper: the `receipt_paper_mm` setting is `80`. Set it to `58` for a 58 mm thermal printer.

## Updating an existing database

No re-import is needed after an update. At every start the app brings the database up to date by itself (`Core/SchemaUpgrade.vb`): it adds the review `remarks` columns to `purchase_orders` and `stock_adjustments` and the `mysql_bin_path` / `backup_folder` settings when they are missing. Every step is safe to run again. If the MySQL user lacks the ALTER privilege, the app says so at start-up and keeps running; approvals need the columns.

## Backups and restore

Admin → **Backup** uses XAMPP's own tools:

- **Back up now** runs `mysqldump` (tables, data, routines and triggers) into `chua_hardware_shop_yyyyMMdd_HHmm.sql`.
- Backups go to the `backup_folder` setting; when it is empty, to this project's `database/backups` folder (or `database\backups` next to the app when it runs elsewhere). Each day gets its own subfolder (`2026-12-15\`), so the newest date folder holds the latest backups; the Restore list shows all of them, newest first. **Open folder** shows the file. Copy recent backups to a USB drive or another PC.
- The tools are found in the `mysql_bin_path` setting (default `C:\xampp\mysql\bin`). Change both in Admin → Settings → Backup; the page warns when `mysqldump.exe` / `mysql.exe` are missing.
- **Restore…** replaces the whole database with the selected file after you type `RESTORE`. A safety copy (`…_before_restore.sql`) is made first, so a restore can be undone by restoring that file. Everyone should close the app first; you are signed out when it finishes, because the restored data may have different users and passwords.
- To restore a backup from elsewhere, copy the `.sql` file into the backup folder and open the Backup page again.

## About the sample data

- All dates are written relative to **the moment you import**: 30 days of sales up to today, purchase orders across the last 5 months, and opening stock 150 days ago. To get fresh "today" data on the dashboards, import both files again.
- 45 products in 8 categories, from 3 suppliers. Besides cement, steel, electrical and paint, the catalogue has blue PVC fittings, a PVC ball valve, black PE water pipe, polyethylene water tanks, coco lumber, more nail sizes, self-tapping screws, work gloves and hacksaws. Every product has a photo, stored in the `product_images` table; the source photos and their credits are in [`products/`](../products/). Prices are typical Philippine retail (December 2026).
- A database imported before product photos existed gets the `product_images` table automatically when the app starts (no data is lost); its products show a placeholder tile until a photo is added in Add / Edit product.
- `products.stock_qty` always equals the sum of that product's `stock_movements` (each product's first movement is `OPENING`). Three products are below their reorder level: Portland Cement, Teflon Tape and Latex Paint.
- `02_seed.sql` is generated. To change the sample data, edit `database/tools/generate_seed.py` and run `python database/tools/generate_seed.py`.

## Troubleshooting

| Problem | Fix |
|---|---|
| `#1046 No database selected` when importing the seed | Import `01_schema.sql` first. The seed starts with `USE chua_hardware_shop;` |
| `#1451 / #1452` foreign key error | The files were imported in the wrong order or one at a time out of sequence. Run `01_schema.sql` again, then `02_seed.sql` |
| Strange characters (e.g. `Ã‚Â²`) in product names | Re-import with the character set set to `utf-8` |
| File too large | Both files are well under phpMyAdmin's default 2 MB limit. If you hit it, raise `upload_max_filesize` in `php.ini` or use the command line |
