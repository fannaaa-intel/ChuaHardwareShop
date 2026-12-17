# Chua Hardware Shop — User Manual

For the staff of E.G. Chua Hardware, 9 Rizal Street, Centro 15, Aparri, Cagayan.
Find your role below and follow its step guides. Everyone should read **1. Getting started** first.

| Role | Read |
|---|---|
| Owner / Manager (Admin) | 1, 2, and skim 3–5 (an Admin can open every module) |
| Cashier | 1, 3 |
| Inventory Clerk | 1, 4 |
| Procurement Officer | 1, 5 |

---

## 1. Getting started (everyone)

### 1.1 Before you start
The shop computer that holds the database must be on, and **MySQL must be running in the XAMPP Control Panel** (green "Running"). If it is not, the app tells you so when it opens. Start MySQL, then open the app again.

### 1.2 Sign in
1. Open **Chua Hardware Shop** from the desktop or Start menu.
2. Type your **username** and **password** (the Admin gives you these), then press **Enter**.
3. On your first sign-in the **Change password** window opens. Type the password you were given, then your new password twice (at least 6 characters), and save.

After 5 wrong passwords the account is locked for one minute. Wait, then try again.

### 1.3 The main window
- **Sidebar (left):** the pages you may open. An Admin also sees **MODULES** (Admin, POS, Inventory, Procurement) to switch between them. Each module has its own color.
- **Header (top):** the page name, the **auto-refresh sign ↻**, the **bell** with items waiting for Admin approval (Admins only), and your name. Click your name to **Change password** or **Log out**.
- **Auto-refresh:** every page updates itself every 30 seconds; there is no Refresh button. The ring around the **↻** sign fills up toward the next update and the sign spins while it updates; a green dot means it worked, an amber ring means the last try failed (it tries again). Your selected row, scroll position and anything you are typing stay as they are, and nothing refreshes while a window is open.
- **Dashboard:** each module opens on its dashboard. Pick a range (**Today · 7 days · 30 days · This month**). Click a number card to open the page behind it.
- **Preview a row:** double-click a row in any table (or select it and press **Enter**) to open its details in a floating card: every column, the status, and for products the photo. **↑ / ↓** move to the previous / next row, **Ctrl+C** copies it, **Esc** closes. Buttons at the bottom (**Edit**, **Approve** …) close the card and open the action.

### 1.4 Keys that work everywhere
| Key | In lists | In windows (dialogs) |
|---|---|---|
| **Enter** | Opens the selected row | Moves to the next field. In one-line prompts (reason, remarks) and on Payment it confirms |
| **Ctrl+Enter** | — | Saves from any field |
| **Esc** | — | Cancels and closes |

Questions that cannot be undone (void, reject, cancel, deactivate) show in **red**. Read them before you click **Yes**.

### 1.5 When something goes wrong
- A **yellow** message means a shop rule stopped the action (for example "not enough stock"). Nothing was saved. Read it, fix the problem and try again.
- A **red** message means an unexpected error. The last action may not have finished. Try once more; if it happens again, tell the Admin. The details are saved on that computer in
  `%LOCALAPPDATA%\ChuaHardwareShop\logs\error-<date>.log` (paste that path into the File Explorer address bar).
- "Cannot connect to the database": MySQL stopped. Start it in XAMPP and try again.

---

## 2. Admin (Owner / Manager)

### 2.1 Read the Admin dashboard
- Cards: **Sales**, **Transactions**, **Low stock**, **Pending approvals** for the chosen range, each compared with the period before.
- **Sales trend** and **Sales by category** charts.
- **Recent activity** (the latest audit-log rows) and **Needs attention** (POs to approve, out-of-stock, damaged, low stock). Double-click an item to open it.

Sales figures count completed sales by sale date. Voids are not counted; returns are shown in the Voids and returns report.

### 2.2 Add a user
1. **Admin › Users › Add user.**
2. Enter the username, full name, role (**Admin, Cashier, Inventory Clerk, Procurement Officer**) and a starting password.
3. Save, and give the person their username and starting password. They change it on first sign-in.

Other buttons on the Users page: **Edit**, **Deactivate** (users are never deleted; their history stays), **Reset password**, **Set Admin PIN**. You cannot deactivate yourself, and the shop always keeps one active Admin.

### 2.3 Set your Admin PIN
Cashiers need an Admin's PIN to void a sale.
1. **Admin › Users**, select yourself, **Set Admin PIN**.
2. Type a 4–6 digit PIN twice and save. Each Admin needs a different PIN, so every void shows who approved it.

### 2.4 Approve or reject (Approvals inbox)
1. Click the **bell**, or **Admin › Approvals**. Tabs: **Purchase requests**, **Purchase orders**, **Stock adjustments**, **Sale voids**. The number on a tab is how many are waiting.
2. Select a row and click **Approve** or **Reject** (or double-click to preview it, then Approve or Reject from the card). The window shows every line.
3. Remarks are optional when approving and required when rejecting. Press **Enter** to confirm.

What happens next:
| Item | Approved | Rejected |
|---|---|---|
| Purchase request | Procurement can convert it to POs | Closed as Rejected |
| Purchase order | Procurement can print it and receive the delivery | Goes back to Draft for Procurement to fix |
| Stock adjustment | Stock changes now (shown in the Stock ledger) | Stock does not change |

**Sale voids** is a review list: voids of the last 30 days, already approved with an Admin PIN at the counter. There is nothing to approve; double-click a row to see the sale.

### 2.5 Settings
**Admin › Settings**: store name, address and TIN (printed on receipts and reports), VAT on/off and rate, receipt footer, **allow negative stock** (leave off unless you really sell before stock is entered), default reorder level, and the XAMPP MySQL folder used for backups. Click **Save**; every screen uses the new values at once.

### 2.6 Audit log
**Admin › Audit log** lists every important action: sign-ins, sales, voids, returns, stock changes, approvals, settings changes, failed PINs. Filter by date, user, module or text.

### 2.7 Back up and restore
- **Back up now** (Admin › Backup) saves a full copy (.sql) into the backup folder. Do it at least daily and copy the latest file to a USB drive.
- **Restore…** replaces **all** data with the selected backup. It makes a safety backup first, asks you to type a confirmation, then signs everyone out.

### 2.8 Reports
**Admin › Reports** shows all 10 reports; each module's **Reports** page shows its own.
1. Click a report card and set its filters (date range, cashier, category, supplier…).
2. **Preview** (F5), **Print** (Ctrl+P), **PDF** or **CSV** (opens in Excel). **Esc** goes back to the cards.

Printing and exporting are recorded in the audit log.

---

## 3. Cashier (POS)

### 3.1 Ring up a sale
1. **POS › New sale** (or **F1** on the POS dashboard).
2. Scan the barcode, or type part of the name or SKU and pick the product (**↑ ↓**, **Enter**).
3. Change a line with the keyboard:
   | Key | Does |
   |---|---|
   | **F2** | Back to the search box |
   | **F4** | Quantity of the selected line (decimals allowed for kg and m) |
   | **F8** | Discount of the selected line |
   | **Del** | Remove the selected line |
   | **F12** | Pay |
   | **Esc** | Clear the search, or cancel the sale |
4. The stock on hand shows on each line. If there is not enough, the line warns you before you pay.

### 3.2 Take payment
1. Press **F12**. Pick the method: **F1 Cash, F2 GCash, F3 Maya, F4 Card**.
2. **Cash:** type the amount tendered; the change shows below. Leaving it empty means the exact amount. **GCash / Maya / Card:** type the reference number.
3. Business buyer: fill in name, TIN and address to print them on the invoice. **VAT-exempt / zero-rated:** choose it and enter the buyer's registered name, TIN and certificate number (required).
4. Press **Enter** or **F12** to complete. The receipt prints. If anything changed (a price, or stock ran out), nothing is saved and the message lists the lines to fix.

### 3.3 Find a sale, reprint, end of day
**POS › Sales history**: search by invoice, customer, reference or date; filter by cashier. Select a sale and use **Details**, **Reprint**, **Return** or **Void**. **End of day** prints the day's summary (sales by payment method, voids, returns). A cashier sees only their own sales.

### 3.4 Customer return
1. **POS › Returns.** Type the invoice number and press **Enter**.
2. Enter the quantity returned on each line (at most what was sold, minus earlier returns).
3. Keep **Restock** ticked if the item goes back on the shelf; untick it if it is defective (it is recorded as damaged stock).
4. Type the reason and click **Process return**. Refund the amount shown in **REFUND TO CUSTOMER**.

### 3.5 Void a sale (needs an Admin)
1. **POS › Sales history**, select the sale, **Void**.
2. The Admin types their **PIN** (Enter), then the reason (Enter). The stock goes back and the sale is marked Voided.
3. A sale that already has returns cannot be voided; return the rest of the items instead. After 5 wrong PINs, PIN checks lock for one minute.

### 3.6 Look up stock
The POS cannot change stock. To check a price or stock, search it in **New sale**: the list shows the price and stock on hand.

---

## 4. Inventory Clerk

### 4.1 Read the Inventory dashboard
Cards: **Total SKUs**, **Stock value** (at cost), **Low stock**, **Out of stock**. Charts: stock in vs. out (30 days), stock value by category. Lists: recent movements, and low stock with a **Create PR** button.

### 4.2 Add a product
1. **Inventory › Products › Add product.**
2. Fill in: name, SKU (unique), barcode (optional), category, unit (pc, kg, m, bag, box, sheet, gal), cost and selling price (selling price includes VAT), reorder level, reorder quantity, preferred supplier.
3. **Opening stock:** what is on the shelf now. It is posted to the Stock ledger as OPENING.
4. **Photo (optional):** click the photo box (or **Choose…**), drag a picture file onto it, or copy a picture and press **Ctrl+V** in the box. JPG, PNG, BMP, GIF and TIFF work; phone photos are turned upright and made smaller automatically. **Replace…** changes it and **Remove** deletes it. WEBP and HEIC pictures must be saved as JPG or PNG first.
5. Save (**Ctrl+Enter**). **Enter** moves between fields, so it never saves a half-filled form.

**Variations** (sizes of the same item): select the main product, **Add variation**, and give the variant label (e.g. "1/2 in", "4 x 8 ft"). A new variation starts with the main product's photo. Editing a product never changes its stock. Price changes reach the POS at once.

**Gallery or list:** the Products page opens as a gallery of photo cards (stock badge, price per unit, stock bar that turns amber when low and red when out). The switch at the top right of the card changes to the table view and back. Click a card to select it, double-click (or **Enter**) to preview it (photo and details) and **Edit product** from there; the arrow keys move between cards.

### 4.3 Categories
**Inventory › Categories**: **Add category**, **Rename**, **Deactivate**.

### 4.4 Adjust stock or record a physical count
1. **Inventory › Stock adjustment › New adjustment**: product, quantity (+ in / − out) and reason. Or **Physical count**: type what you counted; the system works out the difference.
2. The request is **Pending** until an Admin approves it. Only then does the stock change.

### 4.5 Damaged stock
1. **Inventory › Damaged stock › Report damage**: product, quantity, reason. The units leave sellable stock.
2. Then either **Write off** (thrown away), or **Return to supplier** (pick the supplier; an SRET number is created).

Damage found on delivery and defective customer returns appear here automatically.

### 4.6 Stock ledger
**Inventory › Stock ledger**: every movement of a product (opening, sale, void, return, receive, adjustments, damaged, supplier return) with the running balance. Filter by product, date and type.

### 4.7 Low stock → purchase request
1. **Inventory › Low stock** lists products at or below their reorder level, with what is already requested or on order.
2. Tick the products and click **Create purchase request**. One PR (Pending, source Low stock) is made with each product's reorder quantity. Products already on an open PR are skipped and listed.
3. The Admin approves it; Procurement orders it.

---

## 5. Procurement Officer

You can also view Inventory (dashboard, products, stock ledger, low stock) but not change it.

### 5.1 Read the Procurement dashboard
Cards: **Pending PRs**, **POs for approval**, **Deliveries this week**, **Purchases this month**. Monthly purchases chart, top suppliers, open POs and expected deliveries.

### 5.2 Suppliers
**Procurement › Suppliers**: **Add supplier** (name, contact person, phone, e-mail, address, terms), **Edit**, **Deactivate** (not possible while it has open POs), **History** (its POs and prices).

### 5.3 Purchase requests
- **New request** for a manual request: add products and quantities. **Save as draft** or **Submit for approval**.
- Requests from Low stock arrive already Pending, marked **Low stock**.
- When the Admin approves, select the PR and click **Convert to PO**. Each line goes to its product's preferred supplier (choose a supplier for lines without one) at the last cost from that supplier. One PO is made per supplier. Keep "Send the new POs for Admin approval now" ticked to submit them at once.

### 5.4 Purchase orders
1. **New PO** to order directly: supplier, expected date, products, quantities, unit costs.
2. **Submit** it. The Admin approves it (or returns it to Draft with a reason to fix).
3. Once **Approved**, **Print** it and send it to the supplier.
4. **Cancel PO** before anything is received (an Approved PO can be cancelled only by an Admin).

### 5.5 Receive a delivery
1. **Procurement › Receiving**, pick the PO, and type the supplier's **DR no.**
2. Per line, enter the **good** and **damaged** quantities and the cost on the supplier's invoice. **Fill remaining** fills in everything still to come.
3. If any are damaged, write a damage note (e.g. "Torn bags").
4. **Post receipt.** Good units go into stock; damaged units go to Damaged stock; the product cost becomes the new cost; the PO becomes **Partially received** or **Received**. You cannot receive more than is still owed.

Example: 50 ordered, 48 good + 2 damaged arrive → stock +48, 2 in Damaged stock, PO Partially received (2 still owed).

### 5.6 Return damaged stock to the supplier
**Procurement › Supplier returns › Return damaged stock**: pick the damage record (the delivering supplier is suggested), confirm the supplier and reason. An SRET number is created and the damage record closes as Returned to supplier.

### 5.7 Price history
**Procurement › Price history**: the last cost of each product from each supplier; **Deliveries** shows every past delivered cost.
