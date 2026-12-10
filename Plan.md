# Chua Hardware Shop — System Plan

> Integrated **POS + Inventory + Procurement + Admin** system for E.G. Chua Hardware, 9 Rizal Street, Centro 15, Aparri, Cagayan.
> Stack: **VB.NET (WinForms, .NET Framework 4.8)** + **MySQL/MariaDB via XAMPP**.
> Based on three CSU–Aparri BSAIS studies: *Tooltruck Management (Procurement)*, *Inventory Management System for E.G. Chua Hardware*, and *POS System for E.G. Chua Hardware Shop*.

---

## 1. Project identity

| Item | Value |
|---|---|
| System name | **Chua Hardware Shop** |
| Root folder | `ChuaHardwareShop` |
| Solution / project | `ChuaHardwareShop.sln` / `ChuaHardwareShop.vbproj` |
| Root namespace | `ChuaHardwareShop` |
| Database name | `chua_hardware_shop` |
| DB engine | XAMPP MySQL (MariaDB 10.4+), InnoDB, `utf8mb4` |
| Target | Windows 10/11 desktop, single branch, works offline (LAN-only DB) |

---

## 2. Tech stack and packages

| Purpose | Choice |
|---|---|
| IDE | Visual Studio 2022 (Community) – "Windows Forms App (.NET Framework)" VB template |
| Framework | .NET Framework 4.8 (built-in Chart control + ReportViewer support) |
| MySQL driver | `MySqlConnector` (NuGet) |
| Password hashing | `BCrypt.Net-Next` (NuGet) |
| Modern UI controls | `ReaLTaiizor` (NuGet, MIT) for rounded buttons/panels/toggles — or own `GraphicsPath` helper |
| Charts | `System.Windows.Forms.DataVisualization` (built into .NET Framework) |
| Reports | `Microsoft.ReportingServices.ReportViewerControl.Winforms` (RDLC) + CSV export |
| Receipt printing | `System.Drawing.Printing.PrintDocument` (58 mm / 80 mm thermal) |
| Icons | Tabler Icons or Material Icons PNG set (16/20/24 px) in `Assets/Icons` |

---

## 3. Folder structure

```
ChuaHardwareShop/
├── Plan.md
├── README.md
├── database/
│   ├── 01_schema.sql          # all CREATE TABLE statements
│   ├── 02_seed.sql            # roles, admin user, settings, sample data
│   └── backups/               # mysqldump outputs
├── docs/
│   ├── user-manual.md
│   └── test-cases.md
└── src/
    └── ChuaHardwareShop/
        ├── App.config                     # connection string
        ├── Core/
        │   ├── Db.vb                      # connection factory, helpers, transactions
        │   ├── Session.vb                 # current user, role, login time
        │   ├── Theme.vb                   # 60-30-10 palettes per module
        │   ├── UiHelpers.vb               # rounded corners, grid styling, messages
        │   ├── PasswordHasher.vb          # BCrypt wrapper
        │   ├── AuditLogger.vb             # writes to audit_logs
        │   ├── NumberSeries.vb            # INV-/PR-/PO-/GR-/RET- numbers
        │   └── AppSettings.vb             # reads `settings` table
        ├── Controls/                      # KpiCard, ChartCard, ListCard, StatusBadge,
        │                                  # ShadowPanel, EmptyState, SkeletonBlock
        ├── Models/                        # POCO classes (Product, Sale, PurchaseOrder…)
        ├── Repositories/                  # SQL only (one per table group)
        ├── Services/                      # business rules + transactions
        │   ├── StockService.vb            # ★ the ONLY code that changes stock
        │   ├── SalesService.vb
        │   ├── ProcurementService.vb
        │   ├── InventoryService.vb
        │   ├── DashboardService.vb
        │   └── ReportService.vb
        ├── Forms/
        │   ├── Shared/   frmLogin, frmMain (shell + sidebar), frmChangePassword
        │   ├── Admin/    ucAdminDashboard, ucUsers, ucSettings, ucAuditLog, ucReports
        │   ├── POS/      ucPosDashboard, ucNewSale, ucSalesHistory, ucReturns, frmPayment
        │   ├── Inventory/ ucInvDashboard, ucProducts, ucCategories, ucStockAdjust,
        │   │              ucDamaged, ucStockLedger, ucLowStock
        │   └── Procurement/ ucProcDashboard, ucSuppliers, ucPurchaseRequests,
        │                    ucPurchaseOrders, ucReceiving, ucSupplierReturns
        ├── Reports/                       # .rdlc files
        └── Assets/
            ├── Icons/
            └── logo.png
```

**Rules**
- Forms and UserControls hold **no SQL**. They call Services, and Services call Repositories.
- `Option Strict On` and `Option Explicit On` in every file.
- Only **parameterized queries** (`@param`). No string-concatenated SQL.
- Any action that touches more than one table runs in **one transaction**.
- Money is `DECIMAL(12,2)`. Quantity is `DECIMAL(12,3)`, because nails, wire, and rope sell by kilo or meter.
- All dates are stored as `DATETIME` in local time (Asia/Manila).

---

## 4. Users and roles

| Role | Modules it can open | Notes |
|---|---|---|
| **Admin** (Owner/Manager) | Admin, POS, Inventory, Procurement | Approves PRs, POs, voids, and stock adjustments. Manages users and settings |
| **Cashier** | POS | Can look up stock (read-only). Voids need Admin PIN |
| **Inventory Clerk** | Inventory | Can raise purchase requests from low stock (Procurement → PR only) |
| **Procurement Officer** | Procurement (+ Inventory read-only) | Creates POs and receives deliveries |

The sidebar shows only the modules allowed for the logged-in role. Admin can switch between all four.

---

## 5. How the modules connect (integration map)

All four modules share **one database, one product master, one stock ledger, one user/session, and one audit log**.

```
                    ┌────────────────────────────┐
                    │           ADMIN            │
                    │ users · roles · settings   │
                    │ approvals · audit · KPIs   │
                    └──────┬──────────┬──────────┘
          approves voids   │          │   approves PR / PO / adjustments
                           ▼          ▼
 ┌──────────────┐  sale −qty   ┌──────────────┐  low stock → PR  ┌────────────────┐
 │     POS      │ ───────────► │  INVENTORY   │ ───────────────► │  PROCUREMENT   │
 │ sales,returns│ ◄─────────── │ products,    │ ◄─────────────── │ PR → PO → GR   │
 │ receipts     │ price, stock │ stock ledger │  receive +qty    │ suppliers      │
 └──────────────┘  return +qty └──────────────┘  damaged → return └────────────────┘
```

| # | Trigger (module) | Effect (module) | Mechanism |
|---|---|---|---|
| 1 | Sale completed (POS) | Stock goes down (Inventory) | `StockService.Apply(SALE, −qty)` in the same transaction as the sale |
| 2 | Sale voided (POS, Admin PIN) | Stock is restored | `StockService.Apply(VOID, +qty)` |
| 3 | Customer return (POS) | Restock (+qty) **or** send to damaged | `RETURN` movement or `damaged_stock` row |
| 4 | Product at/below reorder level (Inventory) | Shows in Low Stock. One click creates a PR (Procurement) | `purchase_requests.source = 'LowStock'` |
| 5 | PR approved (Admin) | Procurement can convert it to a PO | status `Approved` → `Converted` |
| 6 | Goods received (Procurement) | Stock goes up and the latest cost price is updated (Inventory) | `StockService.Apply(RECEIVE, +qty)` per GR line |
| 7 | Damaged on arrival or in storage (Inventory) | Can be returned to the supplier (Procurement) | `damaged_stock.status → 'ReturnedToSupplier'` + `supplier_returns` |
| 8 | Price or product changes (Inventory) | POS uses the new price immediately | POS always reads `products` live |
| 9 | Anything important (all) | Logged and visible to Admin | `AuditLogger.Log(module, action, details)` |
| 10 | Dashboard (Admin) | Reads KPIs from all modules | `DashboardService` |

### ★ Stock rule (the core of the integration)
`products.stock_qty` is changed **only** by `StockService.Apply(...)`. Each call:
1. Locks the product row (`SELECT … FOR UPDATE`).
2. Validates the change (no negative stock unless Admin allows it in settings).
3. Updates `products.stock_qty`.
4. Inserts a `stock_movements` row with `balance_after`, reference type/id, and user.
5. Runs inside the caller's transaction, so a failed sale or receipt never leaves half-updated stock.

---

## 6. Database design (`chua_hardware_shop`)

### 6.1 Shared / Admin
| Table | Key columns |
|---|---|
| `users` | user_id PK, username UNIQUE, password_hash, full_name, role ENUM('Admin','Cashier','InventoryClerk','ProcurementOfficer'), admin_pin_hash NULL, is_active, last_login, created_at |
| `settings` | setting_key PK, setting_value (store_name, store_address, tin, vat_registered, vat_rate, receipt_footer, allow_negative_stock, default_reorder_level) |
| `audit_logs` | log_id PK, user_id FK, module ENUM('Admin','POS','Inventory','Procurement','System'), action, details TEXT, created_at |
| `number_series` | series_key PK ('INV','PR','PO','GR','RET','SRET'), prefix, last_number, year |

### 6.2 Inventory
| Table | Key columns |
|---|---|
| `categories` | category_id PK, name UNIQUE, is_active |
| `products` | product_id PK, sku UNIQUE, barcode UNIQUE NULL, name, parent_product_id NULL FK (variation of), variant_label NULL (e.g. "1/2 in", "4 x 8 ft"), category_id FK, unit (pc, kg, m, bag, box, sheet, gal), cost_price, selling_price, stock_qty, damaged_qty, reorder_level, reorder_qty, preferred_supplier_id NULL FK, is_active, created_at, updated_at |
| `stock_movements` | movement_id PK, product_id FK, movement_type ENUM('OPENING','SALE','VOID','RETURN','RECEIVE','ADJUST_IN','ADJUST_OUT','DAMAGED','SUPPLIER_RETURN'), qty_change (signed), balance_after, reference_type, reference_id, remarks, user_id FK, created_at |
| `stock_adjustments` | adjustment_id PK, product_id, qty_change, reason, status ENUM('Pending','Approved','Rejected'), requested_by, approved_by, created_at |
| `damaged_stock` | damage_id PK, product_id FK, qty, source ENUM('Storage','Delivery','CustomerReturn'), reason, status ENUM('Reported','ReturnedToSupplier','WrittenOff'), reference_id NULL, reported_by, created_at |

### 6.3 POS
| Table | Key columns |
|---|---|
| `sales` | sale_id PK, invoice_no UNIQUE, cashier_id FK, sale_date, subtotal, discount_total, vatable_sales, vat_amount, vat_type ENUM('Regular','VatExempt','ZeroRated'), vat_exempt_sales, zero_rated_sales, total, amount_paid, change_due, payment_method ENUM('Cash','GCash','Maya','Card'), payment_ref NULL, customer_name NULL, customer_tin NULL, customer_address NULL, exemption_ref NULL (certificate no.), status ENUM('Completed','Voided'), voided_by NULL, void_reason NULL |
| `sale_items` | sale_item_id PK, sale_id FK, product_id FK, qty, unit_price, discount, line_total (what the customer paid for the line: net of VAT on an exempt / zero-rated sale, so returns refund it exactly), qty_returned DEFAULT 0 |

**VAT (BIR invoice breakdown).** Shelf prices include 12 % VAT (rate from settings). Regular sale: VATable = total ÷ 1.12, VAT = total − VATable. VAT-exempt / zero-rated sale (buyer gives a certificate, e.g. PEZA, BOI or DFA): the VAT is taken out ("Less VAT"), total = (subtotal − discounts) ÷ 1.12, reported as VAT-exempt or zero-rated sales; the buyer's registered name, TIN and certificate no. are required. Buyer TIN and address can be printed on any invoice for business buyers. A non-VAT store charges no VAT and reports its sales as VAT-exempt.
| `sale_returns` | return_id PK, return_no UNIQUE, sale_id FK, processed_by, reason, refund_amount, created_at |
| `sale_return_items` | return_item_id PK, return_id FK, sale_item_id FK, product_id, qty, restock BOOL |

### 6.4 Procurement
| Table | Key columns |
|---|---|
| `suppliers` | supplier_id PK, name, contact_person, phone, email, address, terms, is_active |
| `purchase_requests` | pr_id PK, pr_no UNIQUE, requested_by, source ENUM('Manual','LowStock'), status ENUM('Draft','Pending','Approved','Rejected','Converted'), remarks, approved_by, approved_at, created_at |
| `purchase_request_items` | pr_item_id PK, pr_id FK, product_id FK, qty_requested, current_stock_snapshot |
| `purchase_orders` | po_id PK, po_no UNIQUE, pr_id NULL FK, supplier_id FK, status ENUM('Draft','ForApproval','Approved','PartiallyReceived','Received','Cancelled'), order_date, expected_date, total_amount, created_by, approved_by |
| `purchase_order_items` | po_item_id PK, po_id FK, product_id FK, qty_ordered, qty_received DEFAULT 0, unit_cost, line_total |
| `goods_receipts` | gr_id PK, gr_no UNIQUE, po_id FK, supplier_dr_no, received_by, received_at, remarks |
| `goods_receipt_items` | gr_item_id PK, gr_id FK, po_item_id FK, product_id, qty_received, qty_damaged, unit_cost |
| `supplier_returns` | sret_id PK, sret_no UNIQUE, supplier_id, damage_id NULL FK, product_id, qty, reason, created_by, created_at |

Indexes: `products(name)`, `products(barcode)`, `sales(sale_date)`, `stock_movements(product_id, created_at)`, `audit_logs(created_at)`.

---

## 7. Design system (modern 60-30-10)

Font: **Segoe UI** (body 9.75 pt, headers 12–16 pt, KPI numbers 18–22 pt). Shared text: Ink `#0F172A`, Muted `#64748B`, Border `#E2E8F0`.

| Module | 60 % background | 30 % sidebar / header | 10 % accent (active item, primary button, key numbers) |
|---|---|---|---|
| Admin | `#F8F9FC` | `#EEF0FF` | `#5B5BD6` indigo |
| POS | `#FFFFFF` | `#E7F7F0` | `#059669` emerald |
| Inventory | `#F8FAFC` | `#E6F2FD` | `#0284C7` sky |
| Procurement | `#FFFBF7` | `#FFF0E5` | `#EA580C` orange |

Status colors (same everywhere): Success `#16A34A`, Warning `#EAB308`, Danger `#DC2626`.

**UI rules**
- One accent button per screen. Other buttons are white with a 1 px border.
- Cards: white, 12 px radius, 1 px `#EEF0F4` border, 16 px padding.
- Buttons: `FlatStyle.Flat`, `BorderSize = 0`, pill or 8 px radius, 36–40 px high.
- DataGridView: `BorderStyle None`, `CellBorderStyle SingleHorizontal`, `EnableHeadersVisualStyles False`, header color = module 30 %, selection = 30 % tint with Ink text, row height 32 px.
- When the user switches module, `frmMain` calls `Theme.Apply(moduleName)`, which recolors the sidebar, header, and active item.
- Keyboard first in POS: F2 search, F4 quantity, F8 discount, F12 pay, Esc cancel, Del remove line.

### 7.1 Modern dashboard standard (applies to all 4 dashboards)

**Layout (top to bottom, 24 px outer padding, 16 px gap between cards)**
1. **Greeting header:** "Good morning, {FirstName}" (16 pt) + today's date (Muted) on the left; a date-range chip group (Today · 7 days · 30 days · This month) and a refresh icon button on the right.
2. **KPI row:** 4 KPI cards in a `TableLayoutPanel` with equal columns, ~110 px high.
3. **Main row:** a large chart card (≈ 65 % width) + a side card (≈ 35 %) with a doughnut chart or ranked list.
4. **Bottom row:** a "recent activity" table card + an "alerts / needs attention" list card.

**Reusable dashboard controls (in `Controls/`, built once in Phase 2)**
| Control | Look |
|---|---|
| `KpiCard` | White card, 12 px radius, soft shadow. Top-left: 36 px rounded icon chip (module 30 % tint background + accent icon). Label (Muted, 9 pt), value (Ink, 20 pt), delta pill ("▲ 12% vs yesterday", green or red tint) and an optional mini sparkline. Clickable: opens the related page |
| `ChartCard` | White card with title + subtitle and an optional chip filter; hosts a `Chart` |
| `ListCard` | White card with title, "View all" link and rows (avatar/icon, text, right-aligned value or badge) |
| `StatusBadge` | Pill label: Success / Warning / Danger / Info / Neutral tints with dark text in the same color family |
| `ShadowPanel` | Base card: rounded corners + 1 px border + soft drop shadow painted in `OnPaint` (2–3 layers of low-alpha `#0F172A`) |
| `EmptyState` | Icon + one-line message + optional button, shown when there's no data |
| `SkeletonBlock` | Light gray rounded placeholder shown while data loads |

**Chart style:** flat, no 3D, no chart border. Remove vertical gridlines and keep horizontal ones in `#EEF0F4`. Axis labels in Muted, 8.5 pt. Sales trend as a **SplineArea** with accent line + 15 % alpha fill. Category split as a **Doughnut** (`DoughnutRadius = 60`) using accent shades. Peso format `₱#,##0` on axes, tooltips on points.

**Behavior**
- All dashboard controls use `DoubleBuffered = True` (no flicker).
- Data loads asynchronously (`Async/Await` + `Task.Run`). Skeletons show while loading, and the UI never freezes.
- Auto-refresh every 60 seconds while the dashboard is visible, plus a manual refresh button.
- Layout resizes cleanly from 1366×768 up to 1920×1080 (anchors/`TableLayoutPanel` percentages, no fixed absolute positions).
- Hover: cards lighten their border to the module accent at 40 % alpha. Cursor is a hand on clickable cards.
- Numbers animate (count up over ~400 ms) on first load.

**Per-module dashboard content**
| Dashboard | KPI cards | Main chart | Side card | Bottom cards |
|---|---|---|---|---|
| Admin | Sales today, Transactions, Low stock, Pending approvals | Sales trend (SplineArea, selected range) | Sales by category (Doughnut) | Recent activity (audit log) · Needs attention (low stock, POs for approval, damaged) |
| POS | My sales today, My transactions, Average sale, Returns today | Sales per hour today (Column) | Payment methods (Doughnut) | Last 10 sales · Top products today |
| Inventory | Total SKUs, Stock value, Low stock, Out of stock | Stock in vs out (last 30 days, two-series Column) | Stock value by category (Doughnut) | Recent movements · Low-stock list with "Create PR" |
| Procurement | Pending PRs, POs for approval, Deliveries this week, Purchases this month | Monthly purchases (SplineArea) | Top suppliers (ranked list) | Open POs with status badges · Expected deliveries

---

## 8. Module features

### 8.1 Admin
- **Dashboard KPIs:** sales today / this month, transactions today, low-stock count, out-of-stock count, pending PRs, open POs, damaged items, 7-day sales chart, top 5 products.
- **User management:** add/edit/deactivate, reset password, set role, set Admin PIN.
- **Approvals inbox:** PRs, POs, stock adjustments, sale voids (one screen).
- **Settings:** store info, VAT on/off and rate, receipt footer, allow negative stock, default reorder level.
- **Audit log viewer:** filter by date, user, module.
- **Cross-module reports** (see section 9).
- **Backup and restore:** button that runs `mysqldump` from the XAMPP path into `database/backups`.

### 8.2 POS
- Dashboard: my sales today, transactions, last 10 sales.
- New sale: barcode scan or search by name/SKU, cart grid, quantity (decimal allowed for kg/m), line discount, live stock check, VAT breakdown.
- Payment form: Cash (amount tendered, change), GCash/Maya/Card (reference no.).
- Receipt printing (thermal 58/80 mm) + reprint.
- Sales history: search by date, invoice, or cashier. Void needs Admin PIN.
- Returns: by invoice; choose restock or damaged per line; refund amount.
- End-of-day (X/Z-style) summary per cashier.

### 8.3 Inventory
- Dashboard: total SKUs, stock value (cost), low stock, out of stock, damaged, recent movements.
- Products: CRUD, variations (parent + variant label), barcode, category, unit, prices, reorder level/qty, preferred supplier, opening stock.
- Categories: CRUD.
- Stock adjustment: in/out with reason. Needs Admin approval above a threshold.
- Damaged stock: report, write off, or send to Procurement for supplier return.
- Stock ledger: full movement history per product with running balance.
- Low stock list → **"Create purchase request"** (pre-fills the PR with reorder_qty).
- Physical count: enter counted qty; the system posts the difference as an adjustment.

### 8.4 Procurement
- Dashboard: pending PRs, POs for approval, deliveries expected this week, monthly purchases, top suppliers.
- Suppliers: CRUD, contact details, terms.
- Purchase requests: manual or from low stock → submit → Admin approves or rejects.
- Purchase orders: from an approved PR or created directly, grouped by supplier, Admin approval, print PO.
- Receiving (GR): against a PO, partial deliveries allowed, records damaged-on-arrival quantities, posts stock to Inventory.
- Supplier returns: from damaged stock records.
- Price history: last cost per product per supplier.

---

## 9. Reports

| Report | Source module | Filters |
|---|---|---|
| Daily / weekly / monthly sales | POS | date range, cashier, payment method |
| Sales by product / category | POS | date range |
| Voids and returns | POS | date range |
| Inventory list and valuation | Inventory | category |
| Stock movement ledger | Inventory | product, date range, type |
| Low stock / out of stock | Inventory | category |
| Damaged stock | Inventory | status, date range |
| Purchase orders / receiving | Procurement | supplier, status, date range |
| Supplier purchase summary | Procurement | date range |
| Audit trail | Admin | user, module, date range |

Each report can be previewed, printed, and exported to CSV (PDF via ReportViewer).

---

## 10. Phases

| Phase | Name | Output | Depends on |
|---|---|---|---|
| 0 | Setup | Folder, XAMPP DB, VS solution, NuGet packages, DB connection test | — |
| 1 | Database | `01_schema.sql`, `02_seed.sql` | 0 |
| 2 | Core and shell | Core classes, login, `frmMain` shell, sidebar, theme switching, role access, audit log, **dashboard control kit (section 7.1)** | 1 |
| 3 | Inventory | Products, categories, variations, `StockService`, adjustments, damaged, ledger, low stock | 2 |
| 4 | POS | New sale, payment, receipt, history, void, returns (all through `StockService`) | 3 |
| 5 | Procurement | Suppliers, PR (incl. from low stock), PO, receiving → stock, supplier returns | 3 |
| 6 | Admin | Dashboard KPIs, users, approvals inbox, settings, audit viewer, backup | 3, 4, 5 |
| 7 | Reports | All reports in section 9, print, CSV/PDF export | 4, 5, 6 |
| 8 | Integration test and release | End-to-end scenarios, bug fixes, user manual, ISO 25010 test checklist, installer | all |

### Definition of done (every phase)
- Builds with zero errors and no warnings related to `Option Strict`.
- Every new screen follows the section 7 theme, and every dashboard follows section 7.1.
- Every write action creates an audit log entry.
- Multi-table writes run in a transaction and roll back on error.
- Test cases for the phase are added to `docs/test-cases.md` and pass.

---

## 11. End-to-end integration test (Phase 8)

1. Admin logs in → creates a Cashier, an Inventory Clerk, and a Procurement Officer.
2. Clerk adds product *Cement 40kg* (stock 10, reorder level 20, reorder qty 50).
3. Cement appears in **Low Stock** → Clerk clicks **Create PR** → PR is Pending.
4. Admin approves the PR in the approvals inbox.
5. Procurement Officer converts the PR to a PO → Admin approves → PO is printed.
6. Delivery arrives: receive 48 good + 2 damaged → stock = 58, damaged_qty = 2, PO = PartiallyReceived.
7. Damaged 2 → supplier return → damaged status = ReturnedToSupplier.
8. Cashier sells 5 cement → stock = 53, ledger shows SALE −5, receipt prints.
9. Customer returns 1 (restock) → stock = 54.
10. Admin voids another sale with PIN → stock restored.
11. Admin dashboard and reports show matching numbers. The audit log shows every step.

---

## 12. Out of scope
Accounting/general ledger, payroll, HR, multi-branch sync, e-commerce, AI forecasting, mobile app. These are possible future work.
