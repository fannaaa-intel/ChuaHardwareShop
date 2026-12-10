# Test Cases — Chua Hardware Shop

## Phase 0 – Setup

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P0-01 | Solution builds | Open `ChuaHardwareShop.sln`, Build > Rebuild Solution | 0 errors, 0 warnings | Pass |
| P0-02 | Packages restore | Delete `src/ChuaHardwareShop/obj`, then build | MySqlConnector, BCrypt.Net-Next, ReaLTaiizor and ReportViewer are restored | Pass |
| P0-03 | MySQL stopped | Stop MySQL in XAMPP, run the app | Message: "Cannot connect to the database. Start MySQL in XAMPP Control Panel…", then the app closes | Pass |
| P0-04 | Database not imported | Start MySQL without importing `01_schema.sql`, run the app | Message says the `chua_hardware_shop` database was not found and to import the SQL files; the app closes | Pass |
| P0-05 | Connection OK | Start MySQL, import the database (Phase 1), run the app | Message: "Connected to the database." | Pass (checked against an existing database) |

## Phase 2 – Core, login, shell and dashboard control kit

Seed logins: `admin` / `admin123`, `cashier1`, `clerk1`, `procurement1` / `pass123`.
"Harness" = the console check that drives the real classes (AuthService, Session, PageCatalog, NumberSeries, frmMain) against the seeded database and renders the screens to PNG.

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P2-01 | Build | Rebuild the solution | 0 errors, 0 warnings | Pass |
| P2-02 | Admin modules | Sign in as `admin` | Sidebar shows MODULES: Admin, POS, Inventory, Procurement. Opens on the Admin dashboard | Pass (harness) |
| P2-03 | Cashier modules | Sign in as `cashier1` | No MODULES section; only POS pages (Dashboard, New sale, Sales history, Returns). Admin, Inventory and Procurement pages are refused | Pass (harness) |
| P2-04 | Inventory Clerk modules | Sign in as `clerk1` | Only Inventory: Dashboard, Products, Categories, Stock adjustment, Damaged stock, Stock ledger, Low stock | Pass (harness) |
| P2-05 | Procurement Officer modules | Sign in as `procurement1` | Procurement (all 6 pages) + Inventory read-only: Dashboard, Products, Stock ledger, Low stock only. Breadcrumb shows "· read-only" in Inventory. `inventory.adjust` is refused | Pass (harness) |
| P2-06 | Wrong password | Sign in with a wrong password | "Wrong username or password. N tries left…"; one "Login Failed" audit row per try | Pass (harness) |
| P2-07 | Lockout | Enter a wrong password 5 times for one username | 5th try: "Too many failed tries. Try again in 60 seconds." The correct password is refused for 60 s (countdown on screen); other usernames still sign in; a "Login Locked" audit row is written | Pass (harness) |
| P2-08 | Inactive account | Set `is_active = 0` for a user, sign in with the right password | "This account is deactivated…"; no session; "Login Blocked" audit row | Pass (harness, account re-activated afterwards) |
| P2-09 | last_login and audit | Sign in, then log out | `users.last_login` is updated; audit rows "Login" (written in the same transaction as last_login) and "Logout" | Pass (harness) |
| P2-10 | Default password prompt | Sign in with a seed password | Change-password dialog opens right after the shell appears | Pass (harness: `UsesDefaultPassword = True` for all 4 seed users; dialog rendered) |
| P2-11 | Change password | User menu > Change password: wrong current, too short, default, mismatch, then valid | Each invalid case shows a message and nothing changes; valid change shows "Your password has been changed."; old password no longer works, new one does; "Change Password" audit row | Pass for wrong current, too short, same/default and a valid change (harness, seed password restored afterwards). Mismatch message and audit row: Manual |
| P2-12 | Theme switching | As `admin`, click POS, Inventory, Procurement, Admin in the sidebar | Sidebar, header, active item, buttons, cards, charts and grids recolor to the module palette (emerald, sky, orange, indigo) | Pass (harness screenshots) |
| P2-13 | Dashboard 1366×768 | Open "UI kit preview" with the window at 1366×768 | Greeting, chips, 4 KPI cards, trend + doughnut, table + list all visible; no overlap; long text ends with "…" | Pass (screenshot) |
| P2-14 | Dashboard 1920×1080 | Same at 1920×1080 | Cards grow with the window (TableLayoutPanel %); doughnut shows the total in the hole; table shows all rows | Pass (page rendered at the 1920×1080 content size, 1680×1016; the test PC screen is 1366×768) |
| P2-15 | Skeletons and count-up | Open the preview, then click Refresh or another range chip | Skeletons for ~0.9 s, then data; KPI numbers count up on the first load only | Pass (loading screenshot) |
| P2-16 | Chart chips | On "Sales trend" pick 30 days, Per hour, In vs out, Empty | Spline area; column; two-series column with legend; empty state message | Manual |
| P2-17 | KPI click | Click "Low stock items" | Opens Inventory > Low stock (if the role may open it) | Manual |
| P2-18 | Logout | Click the power icon (or user menu > Log out), confirm | Login window shows again; "Logout" audit row | Manual |
| P2-19 | Close window | Click × in the shell, confirm | App exits; "Logout (app closed)" audit row. Choosing No keeps the window open | Manual |
| P2-20 | Window handling | Drag the header, double-click it, resize from an edge, minimize from the taskbar | Moves; maximizes without covering the taskbar; resizes (min 1100×660); minimizes | Manual |
| P2-21 | NumberSeries uniqueness | 40 parallel `NumberSeries.NextNumber("PR")` calls | 40 distinct numbers in order (PR-2026-0007 … PR-2026-0046). INV gives INV-yyyyMMdd-0000. Counters reset yearly, not daily | Pass (harness, counters restored afterwards) |

## Phase 3 – Inventory

"Harness" = a console check that signs in as `clerk1` / `admin` / `procurement1` (Session), calls the real InventoryService, StockService and DashboardService, and renders the new pages and dialogs to PNG. It ran against a throwaway copy of the seeded database (`chua_hardware_shop_p3test`, dropped afterwards), so the real database was not changed.
Seed products used: Portland Cement (#1, 18 bags), Teflon Tape (#13, 8 pcs, already on Pending PR #5), Latex Paint White 4 L (#18, 5 gal, already on Draft PR #6).

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P3-01 | Build | Rebuild the solution | 0 errors, 0 warnings | Pass |
| P3-02 | Seed ledger is consistent | For every product compare `stock_qty` with the newest `stock_movements.balance_after` | They match for all 20 products | Pass (harness) |
| P3-03 | Add product with opening stock | Products > Add product, opening stock 10 | Product saved; ledger shows one OPENING +10 row with balance 10; "Add Product" and "Opening Stock" audit rows | Manual |
| P3-04 | ★ Negative stock blocked in StockService | `StockService.Apply` for more than is on hand (allow_negative_stock = 0) | InsufficientStockException; stock and ledger unchanged (transaction rolled back) | Pass (harness) |
| P3-05 | Adjustment request checks | Request −9 on Teflon (8 on hand); request with a blank reason | "Not enough stock … 8 on hand, 9 needed"; "Enter the reason." Nothing saved | Pass (harness) |
| P3-06 | Request is Pending | Clerk: New adjustment, Teflon, Add, 5, reason | Adjustment shows as Pending; stock still 8; no ledger row yet; "Request Adjustment" audit row | Pass (harness) |
| P3-07 | Only Admin approves | Clerk calls Approve | "Only an Admin can approve stock adjustments." Approve / Reject buttons are hidden for the clerk | Pass (harness: service refuses; buttons: Manual) |
| P3-08 | Approve posts to the ledger | Admin: select the Pending row > Approve > Yes | Stock 8 → 13; ledger row ADJUST_IN +5, balance_after 13, reference ADJ #n, user = admin; status Approved, Approved by = admin; "Approve Adjustment" audit row (module Admin). Approving again is refused | Pass (harness) |
| P3-09 | Reject | Admin rejects a Pending −2 adjustment | Status Rejected; stock unchanged; "Reject Adjustment" audit row | Pass (harness) |
| P3-10 | Approval re-checks stock | Two Pending removals on Latex Paint (−4, −2, stock 5); approve the first, then the second | First: stock 1. Second refused ("1 on hand, 2 needed"), stays Pending, no ledger row | Pass (harness) |
| P3-11 | Physical count equal | Physical count on Cement, counted = 18 | No adjustment; message "The count matches the system stock" | Pass (harness; message: Manual) |
| P3-12 | Physical count difference | Counted 15 (system 18), note "Aisle 1"; Admin approves | Pending −3 with reason "Physical count: counted 15, system 18 - Aisle 1"; after approval ADJUST_OUT −3, stock 15 | Pass (harness) |
| P3-13 | Ledger summary | Stock ledger, pick Teflon, 30 days | Card subtitle: opening + in − out = closing, closing = current stock; every row's balance = previous balance + qty (oldest first) | Pass (harness: 93 + 7 − 87 = 13 over 44 rows) |
| P3-14 | Procurement Officer is read-only | `procurement1` opens Inventory; service call to request an adjustment | Products / Ledger / Low stock show no edit buttons or tick boxes; service refuses with "Your role can view Inventory but not change it." | Pass (harness: service refusal, read-only Low stock render). Other pages: Manual |
| P3-15 | Report storage damage | Damaged stock > Report damage, Cement, 2, "Bags torn" | Stock 15 → 13 (DAMAGED −2, reference DMG #n); damaged_qty 0 → 2; record Reported; "Report Damage" audit row | Pass (harness) |
| P3-16 | Damage above stock | Report 50 damaged on Latex Paint (1 on hand) | "Not enough stock …"; nothing saved | Pass (harness) |
| P3-17 | Write off | Select the Reported record > Write off > Yes | damaged_qty back to 0; no ledger row; status Written off; "Write Off Damage" audit row with the loss at cost. Writing off again is refused | Pass (harness) |
| P3-18 | Return to supplier | Select a Reported record > Return to supplier; supplier defaults to the preferred supplier | SRET number shown (SRET-2026-0002); supplier_returns row (supplier, damage id, product, qty); damaged_qty lowered; status Returned to supplier and the SRET no. shows in the grid; "Supplier Return" audit row | Pass (harness) |
| P3-19 | Low stock list | Open Low stock; filter Low only / Out of stock only | Cement, Teflon and Latex Paint listed with reorder qty, on-order qty, open PR; Out filter lists only stock ≤ 0 | Pass (harness) |
| P3-20 | Create PR from low stock | Tick Cement and Teflon > Create purchase request > Yes | One PR, source LowStock, status Pending, one line for Cement at its reorder qty (200); Teflon skipped "(already on PR-…05)"; the PR no. and skipped items are shown; "Create PR" audit row | Pass (harness) |
| P3-21 | Open PR shows | Reload Low stock | Cement's Open PR column shows the new PR no. | Pass (harness) |
| P3-22 | Nothing to request | Tick only products already on open PRs > Create | "No purchase request was created:" with the reasons; no PR row added | Pass (harness) |
| P3-23 | Nothing ticked | Create purchase request with no ticks | Button is disabled; service says "Tick at least one product first." | Pass (harness: service) |
| P3-24 | Audit trail | Check audit_logs after P3-06…P3-20 | Rows for Request / Approve / Reject Adjustment, Report Damage, Write Off Damage, Supplier Return, Create PR | Pass (harness) |
| P3-25 | Inventory dashboard data | Open Inventory > Dashboard (30 days) | KPIs: 20 SKUs, stock value at cost, 3 low, 0 out; 30 daily stock in/out columns; 6 category slices; recent movements; low-stock list. Today shows per hour | Pass (harness) |
| P3-26 | Dashboard behaviour | Click Refresh / another range chip; wait 60 s | Skeletons on first load, Refresh and range change; the 60 s auto-refresh updates without skeletons | Manual |
| P3-27 | Dashboard navigation | Click Low stock / Out of stock KPIs, "View all", a low-stock row | Opens Low stock filtered to Low / Out / all | Manual |
| P3-28 | Dashboard "Create PR" | Click Create PR on the Low stock card | Confirms the listed products not already on an open PR, creates one PR, shows its number; hidden for the Procurement Officer | Manual |
| P3-29 | Screens render | Render Dashboard, Stock adjustment, Damaged stock, Stock ledger, Low stock (normal and read-only) and the 4 dialogs at 1366 px | No exceptions; layouts as in Plan.md section 7 | Pass (harness screenshots) |

## Phase 4 – POS

"Harness" = a console check that signs in as `cashier1` / `admin` / `clerk1` (AuthService + Session), calls the real SalesService, DashboardService, StockService and ReceiptPrinter, and renders the POS pages and dialogs to PNG. It ran against a throwaway copy of the seeded database (`chua_hardware_shop_p4test`, dropped afterwards), so the real database was not changed.
Seed used: Portland Cement (#1, 18 bags, ₱265), Teflon Tape (#13, 8 pcs), Common Wire Nails 4 in (kg), Concrete Hollow Block 4 in (pc). Admin PIN in the seed: `1234`.

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P4-01 | Build | Rebuild the solution | 0 errors, 0 warnings | Pass |
| P4-02 | VAT-inclusive split | Totals for a ₱1,120.00 cart (VAT 12 %); same cart with `vat_registered = 0` | VATable ₱1,000.00 + VAT ₱120.00 = total; non-VAT store shows no VAT split | Pass (harness) |
| P4-03 | Line rules | Qty 1.5 on a `pc` item; 1.25 on a `kg` item; discount above the line amount; qty 0 | pc refused ("sold per pc: enter a whole number"); kg accepted; the other two refused | Pass (harness) |
| P4-04 | ★ Complete cash sale | Cart: Cement 2 bag + Nails 1.5 kg with ₱10 discount; cash ₱700; customer "Test Buyer" | Invoice `INV-yyyyMMdd-NNNN` (INV-20261209-0283 after the seed); total ₱667.00, VATable = round(total / 1.12, 2), VAT = total − VATable, change ₱33.00; Cement 18 → 16, Nails 74 → 72.5; 2 SALE ledger rows (reference = the sale, remarks = invoice, balance_after = new stock); 2 sale_items; "Complete Sale" audit row | Pass (harness) |
| P4-05 | ★ Shortage rolls back everything | Cart: Cement 1 (in stock) + Teflon 13 (8 on hand) + Hollow Block 99,999 | "The sale was not saved. Not enough stock:" listing **both** short lines; no sales row, no ledger rows, Cement stock unchanged, INV counter unchanged | Pass (harness) |
| P4-06 | Payment checks | Cash ₱1 for ₱265; GCash without reference; GCash with reference 1234567890123 | "cash tendered … is less than the total"; "Enter the GCash reference number."; GCash sale saved with amount paid = total, change 0, reference stored | Pass (harness) |
| P4-07 | Live price and other refusals | Cart price ₱260 while the product is ₱265 (link 8); qty 1.5 pc; discount ₱530 on ₱265; empty cart | "The price of … changed from ₱260.00 to ₱265.00"; whole-number message; discount message; "The cart is empty." Nothing saved | Pass (harness) |
| P4-08 | ★ Return: restock + damaged | On the P4-04 sale: return 3 cement (sold 2), 0.5 bag, blank reason; then 1 cement restock + 0.5 kg nails damaged; then 2 more cement; then the rest | Over-return, half bag and blank reason refused. RET-2026-0004 created, refund = price paid (after discount); Cement +1 (RETURN ledger row, reference SaleReturn); Nails stock unchanged, damaged_qty +0.5, damaged_stock row source CustomerReturn → return item; qty_returned updated; "only 1 bag can still be returned"; refunds of both returns add up exactly to the sale total (₱310.67 + ₱356.33 = ₱667.00) | Pass (harness) |
| P4-V1 | Exempt / zero-rated need buyer data | Zero-rated without TIN; without certificate; VAT-exempt without name; any sale with TIN "12AB" | "needs the buyer's TIN"; "Enter the buyer's zero-rating certificate number"; "needs the buyer's registered name"; "Enter the buyer's TIN as 9 to 14 digits". Nothing saved | Pass (harness) |
| P4-V2 | ★ Zero-rated sale | Same cart as P4-04 (shelf ₱667.00), Zero-rated, buyer "Cagayan Ecozone Builders Inc.", TIN 123-456-789-00000, certificate PEZA-ZR-2026-0412, cash ₱600 | Total ₱595.54 (= 667 ÷ 1.12), Less VAT ₱71.46, zero_rated_sales ₱595.54, VATable and VAT ₱0.00, sale_items line totals add up to ₱595.54, change ₱4.46; TIN, address and certificate stored | Pass (harness) |
| P4-V3 | Zero-rated receipt | Print the P4-V2 sale | "ZERO-RATED SALE", Sold to / Buyer TIN / Address / Certificate no., "Less VAT (12%) -71.46", TOTAL 595.54, Zero-Rated Sales 595.54, VATable and VAT 0.00 | Pass (harness: text + PNG) |
| P4-V4 | Return of a zero-rated sale | Return every line of the P4-V2 sale | Refund ₱595.54 (what was paid), not the VAT-inclusive ₱667.00 | Pass (harness) |
| P4-V5 | VAT-exempt sale | 10 pcs, VAT-exempt, embassy buyer with TIN and DFA certificate | Total = shelf ÷ 1.12; vat_exempt_sales = total; zero-rated 0 | Pass (harness) |
| P4-V6 | Business buyer, regular sale | Regular sale with buyer name, TIN and address | VAT stays included; TIN and address stored and printed; no certificate | Pass (harness) |
| P4-V7 | End-of-day VAT breakdown | End of day after P4-V2…V6 | VATable + VAT + VAT-exempt + zero-rated = sales total; exempt and zero-rated match the `sales` table | Pass (harness) |
| P4-V8 | Payment dialog VAT type | Pick Zero-rated in the payment dialog | Amount due drops to shelf ÷ 1.12 with the breakdown under it; buyer fields become required and the certificate field appears; quick amounts follow the new total. On a non-VAT store the VAT type row is hidden | Pass (harness screenshot) for the first part; non-VAT store: Manual |
| P4-09 | ★ Void with Admin PIN | Wrong PIN; void a sale that has returns; void the GCash sale with PIN 1234 and a reason; void it again; return on it; void with blank reason | "Wrong Admin PIN. 4 tries left." + "Admin PIN Failed" audit row; "has customer returns, so it cannot be voided"; voided, voided_by = admin, reason saved, stock restored (VOID +3 ledger row), "Void Sale" audit row; "already voided"; "was voided; there is nothing to return"; "Enter why the sale is voided." | Pass (harness) |
| P4-10 | Two tills, last units | 12 parallel sales of 1 hammer with 5 in stock | Exactly 5 sold, 7 refused with "Not enough stock", stock 0 (never negative), 5 distinct invoice numbers | Pass (harness) |
| P4-11 | End-of-day per cashier | Cashier opens End of day for today; Admin opens it | Cashier sees only their own row; net = sales − refunds; Cash + GCash + Maya + Card = sales; voids counted separately; cash in drawer = cash sales − refunds. Admin sees every cashier and the store total = SUM(completed sales today) | Pass (harness) |
| P4-12 | POS dashboard data | Load the dashboard as `cashier1` | My sales today and transactions match `sales` for that cashier today; hourly columns and payment-method slices both add up to My sales; 10 last sales; 7-day sparkline; returns today ≥ 2 | Pass (harness) |
| P4-13 | Ledger still consistent | After P4-04…P4-10 compare `stock_qty` with SUM(`stock_movements.qty_change`) | Equal for every product; no product below 0 | Pass (harness) |
| P4-14 | Receipt content | Build the reprint of the P4-04 sale; render 58 mm and 80 mm | Store name, address, "VAT REG TIN", SALES INVOICE, "*** REPRINT ***", invoice, lines with qty × price and discount, Subtotal / Discount / TOTAL, Cash / Change, VATable Sales / VAT (12%) / VAT-Exempt / Zero-Rated, footer | Pass (harness: text + PNG at both widths) |
| P4-15 | PIN lockout | 5 wrong PINs in a row, then the right one | 5th: "Too many tries: PIN checks are locked for 60 seconds"; the right PIN is refused during the lock ("Try again in … seconds") | Pass (harness) |
| P4-16 | Role check | `clerk1` calls CompleteSale | "Your role cannot use the POS." | Pass (harness) |
| P4-17 | Screens render | Render POS dashboard, New sale (cart + search drop-down), Payment (Cash, GCash), Sales history, Sale details, Void, Returns, End of day at 1366 px | No exceptions; layouts as in Plan.md sections 7 and 7.1 | Pass (harness screenshots) |
| P4-18 | Barcode scan | New sale: scan a product barcode (scanner types the code + Enter) | The product is added with qty 1 (or +1 on its line); search bar clears and keeps focus; status "Added …" | Manual |
| P4-19 | Name / SKU search | Type "pipe" | Drop-down lists the PVC pipes with price and a stock badge (green In stock, yellow Low, red Out); ↑ ↓ + Enter or click adds | Manual |
| P4-20 | Quantity prefix | Type `3*` + a barcode, Enter | 3 units added | Manual |
| P4-21 | Live stock check | Add Teflon until the cart holds more than the 8 on hand | Refused in the status line: "Only 8 pc of … in stock"; Qty cell turns red if stock fell below the cart quantity | Manual |
| P4-22 | Keyboard shortcuts | F2, F4 (type 2.5 on a kg line, Enter), F8 (type `5%`), Del, F12, Esc | Search focus; qty 2.5 accepted on kg, refused on pc; 5 % of the line becomes the peso discount; line removed; payment opens; Esc closes the drop-down, then asks to cancel the sale | Manual |
| P4-23 | Payment dialog | Cash: click ₱1,100 quick amount; GCash: complete without reference; F1–F4 switch methods; Enter completes | Change shows live in green ("Still due" in red when short); reference required for GCash / Maya / Card; on success the dialog closes, the cart clears and the green "saved · Change ₱…" banner shows | Manual |
| P4-24 | Receipt printing | Complete a sale with a thermal printer set as default; then with no printer installed | Receipt prints at the `receipt_paper_mm` width (80 by default); with no printer the print preview opens instead | Manual (no printer on the test PC; layout checked by P4-14) |
| P4-25 | Reprint | Sales history > select a sale > Reprint; Sale details > 58 mm > Reprint receipt | Receipt marked "*** REPRINT ***"; "Reprint Receipt" audit row | Manual |
| P4-26 | Sales history filters | Search by invoice / customer / reference; Today / 7 days / 30 days / This month / All; cashier; status | List and subtitle (count, completed total, voided count) follow the filters; Void is disabled for voided or returned sales | Manual |
| P4-27 | Cart kept between pages | Add items, open Sales history, come back to New sale | The cart and customer name are restored ("The cart you left open was restored") for the same user only | Manual |
| P4-28 | Dashboard behaviour | Press F1; click a KPI; double-click a last sale; wait 60 s | New sale opens; KPIs open Sales history / Returns; sale details open; silent auto-refresh | Manual |

## Phase 5 – Procurement

"Harness" = a console check that signs in as `procurement1` / `admin` / `clerk1` (AuthService + Session), calls the real ProcurementService, InventoryService, StockService and DashboardService, and renders the Procurement pages, dialogs and the printed PO to PNG. It ran against a throwaway copy of the seeded database (`chua_hardware_shop_p5test`, dropped afterwards), so the real database was not changed.
Seed used: Portland Cement (#1, 18 bags, cost ₱225.60, supplier 1 Cagayan Valley Builders Supply), Washed Sand (#2, supplier 1), Gate Valve 1/2 in (#14, supplier 2 Northern Luzon Steel), Teflon Tape (#13, on Pending PR-…05), PO-…09 (Partially received), PO-…10 (Approved), PO-…11 (For approval).
Badge colours on every Procurement status: Pending / For approval / Partially received / Low stock = Warning, Approved / Returned = Info, Received / Converted / Active = Success, Rejected / Cancelled / Inactive = Danger, Draft / Manual = Neutral.

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P5-01 | Build | Rebuild the solution | 0 errors, 0 warnings | Pass |
| P5-02 | Supplier add / edit | Add "Test Hardware Supply" with e-mail "bad-mail"; then a valid one; add "test hardware supply" again; edit its terms to "15 days" | "Enter a valid e-mail address…"; saved (name trimmed); "A supplier named … already exists."; terms saved; "Add Supplier" / "Edit Supplier" audit rows | Pass (harness) |
| P5-03 | Supplier deactivate | Deactivate Northern Luzon Steel (has an open PO); deactivate the test supplier; create a PO for it | "… still has 1 open purchase order(s)…"; deactivated (row kept, Inactive badge); PO refused "… is inactive" | Pass (harness) |
| P5-04 | Supplier totals and history | Suppliers page; select a supplier > History | Open POs, Purchased (= SUM good qty × unit cost of its receipts) and Last order per supplier; History shows its POs (status badges), last costs and returns | Pass (harness: totals; dialog rendered) |
| P5-05 | PR line rules | New request: 1.5 bag Cement; Teflon Tape (already on PR-…05); no lines | "… is requested per bag: use a whole number"; "… is already on PR-2026-0005"; "Add at least one product". Nothing saved, PR counter unchanged | Pass (harness) |
| P5-06 | ★ PR Draft → Pending | New request: Cement 50, Sand 20, Gate Valve 5 > Save as draft; open it, change the valve to 6 > Submit for approval | PR-2026-0007, source Manual (Neutral badge), Draft with stock snapshot 18; edit saved; status Pending (Warning badge); a Pending PR can no longer be edited; "Create PR", "Edit PR", "Submit PR" audit rows | Pass (harness) |
| P5-07 | Only Admin approves / rejects | As `procurement1`: Approve; Convert a Pending PR | Approve / Reject buttons hidden; service refuses "Only an Admin can approve purchase requests."; "only approved requests can be converted" | Pass (harness: service; buttons: Manual) |
| P5-08 | ★ Admin approves PR | As `admin`: select PR-…07 > Approve > Yes; approve again | Status Approved (Info badge), approved_by = admin, approved_at set; "Approve PR" audit row (module Admin); second approve refused | Pass (harness) |
| P5-09 | Admin rejects PR | Reject PR-…05 with a blank reason, then with "Enough tape from another order" | "Enter why the request is rejected."; status Rejected (Danger badge), remarks end with "Rejected: Enough tape…"; "Reject PR" audit row | Pass (harness) |
| P5-10 | Low-stock PR shows in Procurement | Create a PR from Inventory > Low stock; open Procurement > Purchase requests | It is listed as Pending with a "Low stock" (Warning) source badge and can be approved and converted like a manual one | Pass (harness: badge colour) / Manual (end to end) |
| P5-11 | ★ Convert PR → POs split per supplier | As `procurement1`: PR-…07 > Convert to PO (preview), expected in 2 days | Preview: Cement and Sand → Cagayan Valley at their last received cost (Cement ₱225.60), Gate Valve → Northern Luzon. Two POs created (PO-…12 ₱12,480.00 = 50 × 225.60 + 20 × 60.00, PO-…13), pr_id set, Draft (or For approval when the box is ticked); PR → Converted (Success badge); converting again refused; "Create PO" + "Convert PR" audit rows | Pass (harness) |
| P5-12 | Convert: product without a supplier | PR for Duplex Outlet whose preferred supplier is cleared; convert without, then with a fallback supplier | Refused listing "Duplex Convenience Outlet"; with Aparri Electrical picked: one PO for that supplier, status For approval | Pass (harness) |
| P5-13 | Direct PO | New PO: expected yesterday; unit cost −1; then Cagayan Valley, Gravel 30 @ ₱70 + Hollow Block 200 @ ₱13 > Submit | "The expected delivery date is in the past."; "A unit cost cannot be negative."; PO For approval (Warning badge), no PR, total ₱4,700.00; editing it afterwards refused ("Only drafts can be edited") | Pass (harness) |
| P5-14 | PO editor costs | New PO: pick a supplier, add a product it delivered before; change the supplier | New line's cost = that supplier's last delivered cost (else product cost); on supplier change it offers to apply the new supplier's last costs | Manual |
| P5-15 | ★ PO approval | Submit the two Draft POs; approve as `procurement1`; approve as `admin` | Officer refused ("Only an Admin can approve purchase orders"); Admin: status Approved (Info badge), approved_by = admin, "Approve PO" audit rows; Admin is offered to print right away | Pass (harness; print offer: Manual) |
| P5-16 | Cancel PO | Cancel a For-approval PO with no reason, then with a reason; cancel PO-…09 (partially received); officer cancels PO-…10 (approved); admin cancels it | "Enter why…"; Cancelled (Danger badge) + "Cancel PO" audit row; "is partially received, so it cannot be cancelled"; "already approved. Only an Admin can cancel it."; admin cancel succeeds | Pass (harness) |
| P5-17 | Print PO | Select an approved PO > Print (or Open > Print PO); try on a For-approval PO | A4 preview: store header, PURCHASE ORDER + number, supplier block, order date / deliver by / terms / PR reference, lines (SKU, description, qty, unit, unit cost, amount), total, Prepared / Approved / Received by; "Print PO" audit row. For approval: Print disabled, service refuses | Pass (harness: PNG of the page, refusal); printing on paper: Manual |
| P5-18 | Receiving refuses bad input | Receive on a Draft PO; on PO-…12: Cement 49 good + 2 damaged (ordered 50); 47.5 bags; nothing entered | "Only approved purchase orders can be received"; "Over-receiving is not allowed. Nothing was posted: … 51 bag delivered, only 50 bag still to receive"; whole-number message; "Enter the quantity received…". Stock and GR counter unchanged | Pass (harness) |
| P5-19 | ★ Damaged on arrival (Plan.md 11, step 6) | Receiving > PO-…12: Cement 48 good + 2 damaged @ ₱230.00, Sand 10 good @ ₱60.00, DR "DR-55501", damage note "Torn bags" > Post receipt | GR-2026-0010 (DR no., received_by, remarks saved). Cement stock 18 → 66 (+48 only); ledger RECEIVE +48, balance 66, reference GoodsReceipt #10. damaged_qty 0 → 2; damaged_stock row source Delivery, status Reported, reference = the GR line, reason "Torn bags (GR-…, PO-…)". goods_receipt_items 48 / 2 / ₱230.00; PO line qty_received = 48 (good units only). PO → Partially received (Warning badge). "Receive Goods" (Procurement) + "Report Damage" (Inventory) audit rows | Pass (harness) |
| P5-20 | ★ Latest cost | Same receipt as P5-19 | Cement cost_price ₱225.60 → ₱230.00 (shown in the result message); Sand unchanged (same cost); price history: Cement / Cagayan Valley last ₱230.00, previous price ₱225.60, change +₱4.40 | Pass (harness) |
| P5-21 | ★ Partial receiving | After P5-19: remaining shows Cement 2 (damaged units still owed), Sand 10; receive Cement 3; receive Sand 4 @ ₱62; then Cement 2 + Sand 6 | Grid "To receive" 2 / 10; 3 refused (over-receiving, 2 left); second delivery: still Partially received, Sand cost → ₱62.00; third delivery completes it: PO → Received (Success badge), Cement stock = 18 + 50. Receiving or cancelling it again is refused | Pass (harness) |
| P5-22 | All units damaged | Gate Valve PO: 0 good + 2 damaged @ ₱999 | Stock and cost_price unchanged; damaged_qty +2; PO Partially received; the ₱999 line is left out of the last cost and price history | Pass (harness) |
| P5-23 | ★ Supplier return of damaged-on-arrival units (Plan.md 11, step 7) | Supplier returns > Return damaged stock > pick the Cement damage record | Supplier defaults to the delivering supplier (from the GR: Cagayan Valley); SRET-2026-0002 created (supplier, damage #, product, qty 2, reason); damaged_qty 2 → 0; damage status ReturnedToSupplier (Info "Returned" badge); sellable stock and stock_movements unchanged (the units never entered stock); "Supplier Return" audit row (Procurement). Returning it again refused | Pass (harness) |
| P5-24 | Inventory return uses the same rule | `clerk1`: Damaged stock > Return to supplier on the valve damage | SRET created, damaged_qty 0, audit row module Inventory | Pass (harness) |
| P5-25 | Role checks | `clerk1` calls any Procurement service; `procurement1` opens Inventory | "Your role cannot change Procurement records."; Inventory stays read-only (Phase 3) | Pass (harness) |
| P5-26 | Ledger and damaged totals consistent | After P5-02…P5-24 compare stock_qty with SUM(qty_change), damaged_qty with open damage records | Equal for every product | Pass (harness) |
| P5-27 | Procurement dashboard data | Load the dashboard (30 days) | Pending PRs = COUNT Pending; POs for approval = COUNT ForApproval; Deliveries this week = Approved / Partially received POs expected before next Monday (overdue counted, shown in the label); Purchases this month = good units received this month at cost, delta vs last month to the same day, 7-day sparkline; 12 monthly SplineArea points (this month = KPI); top suppliers ranked by received value in the chip range; open POs (for approval first) with status badges; expected deliveries soonest first with Overdue / Today / In N days badges | Pass (harness) |
| P5-28 | Dashboard behaviour | Click each KPI, a top supplier, an expected delivery, double-click an open PO; change the range chip; wait 60 s | Purchase requests (Pending), Purchase orders (For approval), Receiving, Suppliers, Receiving with that PO selected, the PO opened; skeletons on range change / refresh; silent auto-refresh | Manual |
| P5-29 | List filters | Purchase requests status filter; Purchase orders status + supplier filter + product search ("Portland") | Lists and subtitles follow the filters | Pass (harness: service filters) / Manual (UI) |
| P5-30 | Screens render | Render Dashboard, Suppliers, Purchase requests, Purchase orders, Receiving, Supplier returns, Price history and 9 dialogs at the 1366 px content size | No exceptions; layouts as in Plan.md sections 7 and 7.1; no clipped headers | Pass (harness screenshots) |
| P5-31 | Receiving keyboard flow | Pick a PO, type quantities in Good / Damaged / Unit cost, Tab between cells; "Fill remaining" | Over-receiving is stopped in the cell with a red note; Fill remaining sets Good = still to receive; the total and "partial delivery / completes the PO" note update live | Manual |

## Phase 6 – Admin

"Harness" = a check that signs in as `admin` (Session), calls the real AdminService, BackupService and DashboardService, and hosts each Admin page in a hidden window (never activated) to render it to PNG at the 1366 px content size. It ran against a throwaway copy of the live database (`chua_p6_test`) with backups written to a scratch folder, so the real database was not changed.
Seed used: PR-2026-0005 (Pending), PO-2026-0011 (For approval, ₱47,000.00), ADJ #4 Tie Wire #16 −1.5 kg (Pending); `admin` has an Admin PIN; 3 products below reorder level, 2 open damage records.

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P6-01 | Solution builds | Rebuild Solution | 0 errors, 0 warnings | Pass |
| P6-02 | Schema upgrade at startup | Start the app on a database imported before Phase 6 (no `remarks` on purchase_orders / stock_adjustments, no `mysql_bin_path` setting) | Columns and settings are added silently (`ADD COLUMN IF NOT EXISTS`, `INSERT IGNORE`); running it again changes nothing; without the ALTER privilege a warning explains what to do and the app still starts | Pass (harness: run twice on the copy) |
| P6-03 | ★ Dashboard KPIs and deltas | Admin > Dashboard, 7 days | Sales = completed sales since 6 days ago (₱62,063), compared with the 7 days before up to the same time (₱60,907): ▲1.9 %; Transactions 56 vs 58: ▼3.4 % (red); Low stock = products at or below reorder level now (3), delta vs the count rebuilt from the ledger a period ago; Pending approvals = waiting now, delta compares requests raised in each period | Pass (SQL spot checks + running app) |
| P6-04 | Dashboard charts | Switch Today / 7 days / 30 days / This month | Trend: this period solid, previous period dashed with a legend; the subtitle repeats the KPI's like-for-like totals; Today is per hour. Category doughnut: top 5 + Other, centre = total; the slices add up to the sales KPI (30 days: ₱295,433 both ways). Empty periods show "No sales yet" | Pass (running app; harness) |
| P6-05 | Dashboard lists and navigation | Recent activity, Needs attention, click KPIs / rows / View all | Newest audit rows with initials and "x min ago"; POs for approval, out of stock, damaged and low stock (max 20); each opens its page (Approvals tab, Low stock, Damaged stock, Audit log) | Pass (render) / Manual (clicks) |
| P6-06 | ★ Approval bell | Sign in as `admin`; another user submits a PR; approve something | Red pill with the total waiting (3), tooltip lists the kinds; updates after each decision, on every page change and every 60 s; hidden for other roles; click opens Approvals | Pass (running app) / Manual (other roles) |
| P6-07 | Approvals tabs | Admin > Approvals | Three tabs with counts ("Purchase requests 1"), the first tab with something waiting opens; oldest first; Amount hidden on Stock adjustments | Pass (running app) |
| P6-08 | ★ Approve PR / PO / adjustment | Approve PR-…05 with remarks "ok from test"; approve ADJ #4 with no remarks | PR Approved with the remarks saved; adjustment Approved, stock 56.5 → 55 kg, ledger row; "Approve PR" / "Approve Adjustment" audit rows; bell and tab counts drop | Pass (harness) |
| P6-09 | ★ Reject with reason | Reject with a blank reason; reject PO-…11 "price too high" | "Enter the reason for rejecting."; PO back to Draft with the reason in Remarks (shown in Procurement > Purchase orders); "Reject PO" audit row | Pass (harness) |
| P6-10 | Adjustment that would go negative | Pending adjustment larger than the stock, `allow_negative_stock` = 0 | The decision dialog shows the warning and only Reject is possible | Pass (service) / Manual (dialog) |
| P6-11 | Stale approval | Approve an item another Admin already decided | "… is already approved" / "no longer exists"; the list reloads | Pass (harness) |
| P6-12 | ★ Users: add / edit | Add `admin2` (Admin); add `ADMIN2` again; edit a user | New user listed, "Add User" audit row; "The username "ADMIN2" is already taken."; "Edit User" row lists each change (old -> new) | Pass (harness) |
| P6-13 | ★ Users: self and last Admin | As `admin`: change own role to Cashier; deactivate self; deactivate the only active Admin | "You cannot remove your own Admin role…"; "You cannot deactivate your own account." (Deactivate is disabled on your own row); "… is the only active Admin. Make another user an Admin first." | Pass (harness) |
| P6-14 | ★ Admin PIN rules | Set PIN 1111; 12a4; on a Cashier; 4826 for admin2; 4826 for admin | "not one digit repeated"; "must be 4–6 digits" (the PIN boxes accept digits only); "Only Admin accounts have an Admin PIN"; saved ("Set Admin PIN" audit row, PIN column "Set"); "Another Admin already uses this PIN" | Pass (harness) |
| P6-15 | PIN cleared on demotion; Clear PIN | Demote admin2 to Cashier; Admin PIN ▾ > Clear PIN on an Admin | Demotion clears the PIN ("(Admin PIN cleared)" in the audit row); Clear asks first, PIN column shows "Not set" in amber | Pass (harness) / Manual (menu) |
| P6-16 | Reset password | Reset with "abc"; with mismatched values; with a valid one | "needs at least 6 characters"; "do not match"; saved with a "Reset Password" audit row; the user signs in with the new password | Pass (harness) / Manual (sign in) |
| P6-17 | Deactivate / activate | Deactivate admin2; filter "All users"; activate | Confirm in red; inactive users drop out of "Active users", show the Inactive badge under "All users", cannot sign in; activate restores them | Pass (harness: service) / Manual (sign in) |
| P6-18 | ★ Settings validation | VAT rate 75; TIN 12345; MySQL bin folder C:\nowhere | "VAT rate (%) must be from 0 to 50."; "The TIN must look like 000-000-000…"; "mysqldump.exe was not found in …"; nothing saved | Pass (harness) |
| P6-19 | ★ Settings save and reload | Change Default reorder level to 15 (VAT 12.000 unchanged) > Save changes | "1 setting was saved."; one "Edit Settings" audit row `default_reorder_level: "10" -> "15"`; AppSettings returns 15 at once (new products pre-fill 15); the page reloads; "n unsaved changes" shows while editing; Reload asks before discarding | Pass (harness) / Manual (unsaved prompt) |
| P6-20 | Settings page layout | Open Admin > Settings | Cards Store / Sales and VAT / Inventory / Backup (then "Other" for unknown keys); On/Off combos, 58/80 combo, multi-line footer, folder boxes with Browse…; help text muted under each label | Pass (harness screenshot) |
| P6-21 | ★ Audit log filters and paging | Dates Nov 11 – Dec 10; Module Admin; User "System (no user)"; search; Next / Prev | Subtitle "1–100 of 400, newest first"; Admin = 26 rows; System-only = the 2 failed logins of unknown users; Prev/Next enabled only when there is a page; a page past the end shows the last page; double-click shows the full details; Reset restores the defaults | Pass (harness) / Manual (clicks) |
| P6-22 | ★ Backup | Admin > Backup > Back up now | `chua_hardware_shop_yyyyMMdd_HHmm.sql` (192 KB) in the backup folder, listed newest first; "Backup Database" audit row; the password never appears on the command line (MYSQL_PWD) | Pass (harness) |
| P6-23 | Backup tools missing | Set the MySQL bin folder to a folder without mysqldump.exe (direct DB edit) | Backup page shows "⚠ mysqldump.exe was not found…" in red with "Change in Settings"; Back up now and Restore… are disabled | Pass (service) / Manual (page) |
| P6-24 | ★ Restore | Insert a probe row, select the backup > Restore… > type RESTORE | Strong confirmation (red button, typed word); a `_before_restore` safety backup is made first; the probe row is gone; "Restore Database" audit row; the user is told and signed out | Pass (harness: service) / Manual (sign-out) |
| P6-25 | Restore refuses a non-dump | Restore a .sql file that is not a mysqldump file | "not_a_dump.sql is not a MySQL backup made by mysqldump."; database unchanged, no safety backup | Pass (harness) |
| P6-26 | Remarks columns | Procurement > Purchase orders; Inventory > Stock adjustment | "Remarks" / "Admin remarks" columns show the approval remarks / rejection reasons | Pass (render) |
| P6-27 | Admin pages render | Dashboard, Approvals, Users, Settings, Audit log, Backup at 1366×768 | No exceptions; nothing clipped (the "Users" page crash from a combo box creating its handle early is fixed) | Pass (harness screenshots + running app). 1920×1080: Manual (this PC's screen is 1366×768) |
| P6-28 | Only Admins | Call any AdminService / BackupService method as `cashier1` | "Only an Admin can do this." (Unauthorized); the Admin module is not in the sidebar | Pass (service guard) / Manual |

## Phase 7 – Reports

"Harness" = a console check placed next to the built exe that signs in through Session (as `admin`, then as cashier `Maria Santos`), calls the real ReportService.Run, ReportService.ToCsv and ReportRenderer.RenderPdf for each report, and rasterizes the PDFs to PNG for review. It only reads data; it never calls Print / Export, so it wrote no audit rows. The dashboard figures were checked with the same SQL the dashboards use (DashboardRepository), run in the mysql CLI.
Data used: live database on Dec 10, 2026: 282 sales from Nov 10 to Dec 9 (none yet today), 20 active products, 11 POs.

| ID | Test | Steps | Expected result | Status |
|---|---|---|---|---|
| P7-01 | Solution builds | Rebuild Solution | 0 errors, 0 warnings (Option Strict on) | Pass |
| P7-02 | ★ Every report renders | Run all 10 reports from Jan 1, 2020 to today and render each to PDF | No exceptions; header shows store name, address, TIN, title, date range (or "As of …" for snapshot reports), "Printed by … on …"; the module accent color only on the header rule; repeated column headers; bold totals row; "Page x of y" footer (ledger 30 pages, audit trail 18) | Pass (harness PDFs) |
| P7-03 | ★ Sales today = Admin "Sales today" | Daily sales, today to today | Net sales = SUM(total) of Completed sales from today 00:00 (₱0.00 both; Dec 9 alone: ₱4,114.00 both) | Pass (harness + SQL) |
| P7-04 | ★ Sales by product = sales total | Sales by product and Daily sales, same range (all time; this month) | Amount total = net sales total (₱314,429.00; ₱94,942.00); = SUM of Completed sale line totals; % of sales adds up to 100.0% | Pass (harness + SQL) |
| P7-05 | ★ Valuation = Inventory "Stock value" | Inventory list and valuation, all categories | Value at cost total = dashboard stock value (₱160,782.26); category subtotals add up to it | Pass (harness + SQL) |
| P7-06 | ★ Low stock = Admin low-stock KPI | Low stock / out of stock, all categories | Row count = active products at or below reorder level, out of stock included (3 both) | Pass (harness + SQL) |
| P7-07 | ★ Supplier summary = Procurement "Purchases this month" | Supplier purchase summary, Dec 1 – today | Received value total = good units received × unit cost by receiving date (₱19,600.00 both); Share adds up to 100.0% | Pass (harness + SQL) |
| P7-08 | Date range inclusive by day | Pick From = To = Dec 9 | Includes Dec 9 00:00:00 to 23:59:59 (query uses `< To + 1 day`); From later than To is swapped, not an error | Pass (harness: Dec 9 = ₱4,114.00) |
| P7-09 | ★ CSV export | Export CSV of Inventory valuation, Daily sales, Supplier summary | File starts with the UTF-8 BOM (EF BB BF); peso headers say "(₱)"; plain numbers (12220.00, 562.5, 19.1%); dates yyyy-MM-dd; text with commas quoted; last line "Total (n rows)" with the same totals as the preview | Pass (harness CSVs) / Manual (opens in Excel with ₱ shown) |
| P7-10 | CSV formula guard | A text value starting with = + - @ (e.g. a remark "=SUM(A1)") | Written as `'=SUM(A1)` so Excel shows it as text and does not run it | Pass (code review) / Manual |
| P7-11 | ★ Cashier sees only own sales | Sign in as a Cashier, open POS > Reports, ask for another cashier | Only the 3 POS reports are listed; the cashier filter is fixed to themselves (Maria: ₱264,351.00 even when cashier 1 is requested) | Pass (harness) |
| P7-12 | Role access | As a Cashier, run Inventory list and valuation through ReportService | "Your role cannot open the Inventory list and valuation report." (Unauthorized); Admin > Reports shows all 10 cards grouped by module; each module's Reports page shows only its own | Pass (harness: service) / Manual (pages) |
| P7-13 | ★ Print and export are audited | Print a report; export PDF; export CSV | One "Print Report" / "Export Report" audit row each, in the report's module, with title, range, filters, file name and row count. Preview alone is not logged | Manual |
| P7-14 | Stale preview | Preview, change a filter, then Print / PDF / CSV without previewing again | The report is run again with the new filters first, so the output matches the filters shown | Manual |
| P7-15 | Workspace keys | F5; Ctrl+P; Esc | Preview; Print; back to the report cards | Manual |
| P7-16 | Filters per report | Open each report | Filters as in Plan.md section 9 (e.g. ledger: product, date range, type; audit: user incl. "System (no user)", module, date range); pick lists include inactive products, categories and suppliers | Manual |
| P7-17 | Empty result | Daily sales for today before any sale | Preview shows the header and a ₱0.00 totals row, no error; CSV has the header and totals line only | Pass (harness: today returns 0 rows with zero totals) / Manual (preview and CSV) |
| P7-18 | Column gutter | Stock movement ledger | The right-aligned Balance column does not run into the User column beside it (10 pt gutter after a numeric column) | Pass (harness PNG) |

## Phase 8 – Integration test, polish and release

### 8.1 End-to-end integration test (Plan.md section 11)

Run with `powershell -ExecutionPolicy Bypass -File tests\e2e\run-e2e.ps1` (XAMPP MySQL running, solution built). The script imports a fresh copy of `01_schema.sql` + `02_seed.sql` as **`chua_hardware_shop_e2e`** (the real `chua_hardware_shop` database is never touched), then `tests/e2e/E2E.vb` drives the real services (AuthService, AdminService, InventoryService, ProcurementService, SalesService, DashboardService, ReportService) as each role and checks the database after every step.

Last run: 2026-12-10, Debug build, MariaDB (XAMPP) — **39 checks, 0 failed**. Sales/transaction totals in E2E-11 depend on what the seed already holds for today, so the script compares the dashboard and the report against the database instead of a fixed number.

| ID | Module | Steps | Expected | Actual | Pass/Fail |
|---|---|---|---|---|---|
| E2E-01 | Admin | Admin signs in, adds a Cashier, an Inventory Clerk and a Procurement Officer | 3 users with those roles; one "Add User" audit row each | Cashier, InventoryClerk, ProcurementOfficer; audit rows present | Pass |
| E2E-01b | Admin | Admin sets their Admin PIN (needed for step 10) | `admin_pin_hash` set; "Set Admin PIN" audited | Set; audited | Pass |
| E2E-02 | Inventory | Clerk adds *Cement 40kg*: unit bag, opening stock 10, reorder level 20, reorder qty 50 | stock_qty = 10; ledger OPENING +10, balance 10 | 10; OPENING 10 / 10 | Pass |
| E2E-03 | Inventory → Procurement | Cement shows in Low stock; Clerk clicks **Create PR** | Listed; PR source LowStock, status Pending, qty 50 | Listed; Pending LowStock 50 | Pass |
| E2E-03c | Security | Clerk tries to approve the PR | Refused (UnauthorizedAccessException) | Refused | Pass |
| E2E-04 | Admin | Admin opens Approvals → Purchase requests, approves the PR | PR in the inbox; status Approved; "Approve PR" audited | In inbox; Approved | Pass |
| E2E-05 | Procurement → Admin | Officer converts the PR (sent for approval); Admin approves the PO; Officer prints it | PR Converted; PO ForApproval → Approved; "Print PO" audited | Converted / ForApproval → Approved; 1 Print PO row | Pass |
| E2E-06x | Procurement | Try to receive 51 of 50 ordered | Refused, nothing posted | Refused (BusinessRuleException) | Pass |
| E2E-06 | Procurement → Inventory | Receive 48 good + 2 damaged at ₱232 | stock 58, damaged_qty 2, PO PartiallyReceived, cost ₱232 | 58, 2, PartiallyReceived, 232 | Pass |
| E2E-07 | Procurement | Return the damaged 2 to the supplier | Damage record ReturnedToSupplier; damaged_qty 0; sellable stock still 58 | ReturnedToSupplier; 0; 58 | Pass |
| E2E-08x | POS | Cashier tries to sell 500 bags | Refused, stock unchanged | InsufficientStockException; 58 | Pass |
| E2E-08 | POS → Inventory | Cashier sells 5, cash ₱1,500 | stock 53; ledger SALE −5 balance 53; change ₱175 | 53; SALE −5 / 53; ₱175 | Pass |
| E2E-09 | POS → Inventory | Customer returns 1 (restock) | stock 54; refund ₱265 | 54; ₱265 | Pass |
| E2E-10x | POS | Void a second sale (3 bags, GCash) with a wrong PIN | Refused; "Admin PIN Failed" audited | Refused; audited | Pass |
| E2E-10 | POS → Admin | Void it with the Admin PIN | stock back to 54; sale Voided, voided_by = admin | 54; Voided admin | Pass |
| E2E-11a | Admin | Admin dashboard, range Today | Sales and Transactions KPIs = completed sales in the DB | Equal (₱6,764.00 / 8 on the last run) | Pass |
| E2E-11c | Reports | Daily sales report for today | Gross − discounts = dashboard Sales | Equal | Pass |
| E2E-11d | Reports | Voids and returns report for today | Lists the voided invoice and the RET number | Both listed | Pass |
| E2E-11e | Admin | Approvals → Sale voids | The voided sale is listed for review | Listed | Pass |
| E2E-11f | Inventory | Sum of every ledger row for the product | = stock_qty (54) | 54 | Pass |
| E2E-11g | Admin | Audit log since the start of the run | Add User, Set Admin PIN, Add Product, Opening Stock, Create PR, Approve PR, Create PO, Convert PR, Approve PO, Print PO, Receive Goods, Report Damage, Supplier Return, Complete Sale, Process Return, Admin PIN Failed, Void Sale, Login, Logout | None missing | Pass |
| E2E-M1 | POS | Print the receipt of step 8 on the thermal printer (or "Microsoft Print to PDF") | 58/80 mm receipt with VAT breakdown; reprint is audited | Not run here (needs a printer) | Manual |
| E2E-M2 | Procurement | Print the approved PO of step 5 | PO layout with supplier, lines, totals, signatures | Not run here (needs a printer) | Manual |

### 8.2 Phase 8 fixes and polish

| ID | Module | Steps | Expected | Actual | Pass/Fail |
|---|---|---|---|---|---|
| P8-01 | Build | Rebuild the solution (Debug) | 0 errors, 0 warnings | 0 errors, 0 warnings | Pass |
| P8-02 | Shell | Sign in as Admin and open each module's sidebar | No "UI kit preview" item in any module (the demo page is removed from the project) | `PageCatalog` has no `.demo` page (harness P8-R1) | Pass |
| P8-03 | Admin | Admin → Approvals → **Sale voids** tab | Voids of the last 30 days: invoice, cashier, voided by, amount, reason. No Approve/Reject buttons; double-click opens the sale. Tab label has no count (nothing to decide) | Service side checked (E2E-11e); screen not run here | Manual |
| P8-04 | Admin | Call Approve/Reject for a SaleVoid item | Refused: "Sale voids were already authorized with an Admin PIN…" | By code review (`AdminService.RequireDecidable`) | Manual |
| P8-05 | All | Force an unexpected error (e.g. stop MySQL, then click Refresh on a list page) | Friendly message (database: what to check; other: "Something went wrong… details were saved in …\logs"); app keeps running; entry in `%LOCALAPPDATA%\ChuaHardwareShop\logs\error-yyyyMMdd.log` | Log file written (harness P8-R2); message not run here | Manual |
| P8-06 | All | Background task fails nobody awaited | Logged, app does not close | By code review (`TaskScheduler.UnobservedTaskException`) | Manual |
| P8-07 | Dashboards | Stop MySQL while a dashboard is open; wait for the 60 s auto-refresh | No pop-up every minute; the failure is written to the error log; manual Refresh still shows the message | By code review | Manual |
| P8-08 | Dialogs | In Add product, type in Name and press Enter | Focus moves to the next field; nothing is saved | Not run here | Manual |
| P8-09 | Dialogs | Ctrl+Enter in any field of an edit dialog; Esc | Ctrl+Enter saves; Esc cancels | Not run here | Manual |
| P8-10 | Dialogs | Reject a PO and press Enter in the reason box | The rejection is sent (one-field prompts save on Enter) | Not run here | Manual |
| P8-11 | POS | Payment: Enter in Amount tendered (empty) | Sale completes for the exact amount (unchanged behavior) | Not run here | Manual |
| P8-12 | POS | Void: Enter in PIN, then Enter in reason | PIN → reason → void (unchanged behavior) | Not run here | Manual |
| P8-13 | Dashboards | Each dashboard at 1366×768 and 1920×1080, maximize/restore | KPI row 4 equal columns, main row ≈65/35, no clipping, no flicker; skeletons on first load | Not run here | Manual |

### 8.3 Code review checklist (Plan.md section 3 rules)

| Rule | How it was checked | Result |
|---|---|---|
| No SQL in Forms / UserControls | `grep` for SELECT/INSERT/UPDATE/DELETE outside `Repositories/` | Only `Core/Db.vb` (connection test) and `Core/SchemaUpgrade.vb` (idempotent DDL). SQL in `AuditLogger`, `AppSettings` and `NumberSeries` was moved to `AuditLogRepository`, `SettingsRepository` and the new `NumberSeriesRepository` |
| `products.stock_qty` changed only by `StockService` | `grep` for writes to stock_qty / damaged_qty | Only `StockRepository.UpdateStockQty` / `UpdateDamagedQty`, called only from `StockService.Apply` / `ApplyDamaged` (both require the caller's transaction) |
| Multi-table writes in one transaction | Every service write goes through `Db.RunInTransaction`; repository writes take `(cn, tx)` | No write outside a transaction except single-row audit rows for print/export/backup events |
| Every write is audited | E2E-11g + review of each service write method | All write methods log, inside the same transaction |
| Option Strict / Explicit | Project-level `OptionStrict On`, `OptionExplicit On`; every file also declares them | 0 warnings |
| Dashboards never block the UI thread | All four dashboards load with `Await Task.Run(...)`, version-guarded, timer only while visible | OK |
| Parameterized queries only | Review of `Repositories/` | Only `@param`; dynamic parts are fixed SQL fragments chosen in code |

## ISO/IEC 25010 quality checklist

| Characteristic | Sub-characteristics | Features that show it | Evidence |
|---|---|---|---|
| **Functional suitability** | Completeness, correctness, appropriateness | All four modules of Plan.md section 8; the 10 integration links of section 5; VAT breakdown (Regular / VAT-exempt / zero-rated); partial receiving; returns to stock or damaged | E2E-01 … E2E-11 (stock 10 → 58 → 53 → 54 → 51 → 54 as specified); Phase 3–7 tables |
| **Performance efficiency** | Time behavior, resource use, capacity | Async dashboards with skeletons; one round trip per KPI group; indexes on products(name, barcode), sales(sale_date), stock_movements(product_id, created_at), audit_logs(created_at); paged audit log; product search limit | Dashboards stay responsive while loading (P8-13); seed data holds 282 sales over 30 days and the reports preview them (Phase 7) |
| **Compatibility** | Co-existence, interoperability | Runs beside XAMPP on Windows 10/11; MariaDB/MySQL via MySqlConnector; CSV export (Excel), PDF export, standard Windows printing (thermal 58/80 mm) | P7 export tests; E2E-M1/M2 |
| **Interaction capability (usability)** | Recognizability, learnability, operability, user-error protection, engagement, inclusivity | Module color themes (60-30-10); role-based sidebar; keyboard-first POS (F1–F12, Esc, Del); Enter = next field, Ctrl+Enter = save, Esc = cancel in dialogs; empty states on every list; confirmations for irreversible actions (red); plain-language messages that say what to do; user manual per role | P8-08 … P8-12; `docs/user-manual.md` |
| **Reliability** | Faultlessness, availability, fault tolerance, recoverability | One transaction per business action (a failed sale/receipt changes nothing); row locks (`SELECT … FOR UPDATE`) on stock and number series; global exception handler + error log; backup and restore with a safety copy | E2E-06x, E2E-08x/08y (refused actions leave stock unchanged); P8-05 … P8-07; Phase 6 backup tests |
| **Security** | Confidentiality, integrity, non-repudiation, accountability, authenticity, resistance | BCrypt passwords and Admin PINs; login lockout after 5 tries; PIN lockout; role checks in every service (not only in the UI); parameterized SQL; audit log of every write, login and failed PIN; the change-password window opens on sign-in while the default password is still in use | E2E-03c, E2E-10x, E2E-11g; Phase 2 login tests |
| **Maintainability** | Modularity, reusability, analysability, modifiability, testability | Layers Forms → Services → Repositories; one `StockService`; shared controls (KpiCard, ChartCard, ListCard, TableCard, DialogBase, ListPageBase); `Option Strict On`; repeatable E2E script | 8.3 code review checklist; `tests/e2e/run-e2e.ps1` |
| **Flexibility (portability)** | Adaptability, installability, replaceability | Connection string in `App.config`; settings table (VAT, receipt footer, negative stock, MySQL path); layouts scale from 1366×768 to 1920×1080; schema upgrade on start for older databases | P8-13; Phase 6 settings tests; first-run checklist (release step, Phase 8 item 6 — on hold) |
