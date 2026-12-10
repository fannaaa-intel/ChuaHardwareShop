-- =============================================================================
--  Chua Hardware Shop - database schema
--  Database : chua_hardware_shop
--  Target   : XAMPP MySQL (MariaDB 10.4+), InnoDB, utf8mb4_unicode_ci
--  Source   : Plan.md section 6
--
--  Run this file first, then 02_seed.sql.
--  WARNING: this script DROPS the whole chua_hardware_shop database.
--
--  Conventions
--    * Money      -> DECIMAL(12,2)
--    * Quantities -> DECIMAL(12,3)  (nails, wire and rope sell by kg or metre)
--    * Dates      -> DATETIME, local time (Asia/Manila)
--    * Every foreign key is ON DELETE RESTRICT: records are deactivated
--      (is_active = 0) or voided, never deleted.
--    * Tables are created in dependency order, so the file runs top to bottom.
-- =============================================================================

DROP DATABASE IF EXISTS chua_hardware_shop;
CREATE DATABASE chua_hardware_shop
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_unicode_ci;
USE chua_hardware_shop;

SET NAMES utf8mb4;
SET time_zone = '+08:00';

-- =============================================================================
--  6.1  Shared / Admin
-- =============================================================================

CREATE TABLE users (
    user_id         INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    username        VARCHAR(50)     NOT NULL,
    password_hash   VARCHAR(100)    NOT NULL,              -- BCrypt
    full_name       VARCHAR(100)    NOT NULL,
    role            ENUM('Admin','Cashier','InventoryClerk','ProcurementOfficer') NOT NULL,
    admin_pin_hash  VARCHAR(100)    NULL,                  -- BCrypt, Admin only
    is_active       TINYINT(1)      NOT NULL DEFAULT 1,
    last_login      DATETIME        NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (user_id),
    UNIQUE KEY uq_users_username (username)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Keys: store_name, store_address, tin, vat_registered, vat_rate,
--       receipt_footer, allow_negative_stock, default_reorder_level,
--       receipt_paper_mm (58 or 80: thermal receipt width),
--       mysql_bin_path (folder of mysqldump.exe / mysql.exe for Admin > Backup),
--       backup_folder (where backups go; empty = the project's database\backups)
CREATE TABLE settings (
    setting_key     VARCHAR(50)     NOT NULL,
    setting_value   VARCHAR(500)    NULL,
    PRIMARY KEY (setting_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE audit_logs (
    log_id          BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
    user_id         INT UNSIGNED    NULL,                  -- NULL = system / failed login
    module          ENUM('Admin','POS','Inventory','Procurement','System') NOT NULL,
    action          VARCHAR(100)    NOT NULL,
    details         TEXT            NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (log_id),
    KEY idx_audit_logs_created_at (created_at),
    CONSTRAINT fk_audit_logs_user FOREIGN KEY (user_id)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- One row per document type: INV, PR, PO, GR, RET, SRET.
-- Number format used by NumberSeries.vb: {prefix}{year}-{last_number:000000}
CREATE TABLE number_series (
    series_key      VARCHAR(10)     NOT NULL,
    prefix          VARCHAR(10)     NOT NULL,
    last_number     INT UNSIGNED    NOT NULL DEFAULT 0,
    `year`          SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY (series_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- =============================================================================
--  6.2  Inventory (part 1) + 6.4 suppliers
--  suppliers is created here because products.preferred_supplier_id needs it.
-- =============================================================================

CREATE TABLE categories (
    category_id     INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    name            VARCHAR(100)    NOT NULL,
    is_active       TINYINT(1)      NOT NULL DEFAULT 1,
    PRIMARY KEY (category_id),
    UNIQUE KEY uq_categories_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE suppliers (
    supplier_id     INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    name            VARCHAR(150)    NOT NULL,
    contact_person  VARCHAR(100)    NULL,
    phone           VARCHAR(30)     NULL,
    email           VARCHAR(100)    NULL,
    address         VARCHAR(255)    NULL,
    terms           VARCHAR(50)     NULL,                  -- e.g. COD, 15 days, 30 days
    is_active       TINYINT(1)      NOT NULL DEFAULT 1,
    PRIMARY KEY (supplier_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE products (
    product_id            INT UNSIGNED  NOT NULL AUTO_INCREMENT,
    sku                   VARCHAR(30)   NOT NULL,
    barcode               VARCHAR(50)   NULL,
    name                  VARCHAR(150)  NOT NULL,
    parent_product_id     INT UNSIGNED  NULL,              -- variation of
    variant_label         VARCHAR(50)   NULL,              -- e.g. "1/2 in", "4 x 8 ft"
    category_id           INT UNSIGNED  NOT NULL,
    unit                  VARCHAR(10)   NOT NULL DEFAULT 'pc',
    cost_price            DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    selling_price         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
    stock_qty             DECIMAL(12,3) NOT NULL DEFAULT 0.000,  -- changed ONLY by StockService
    damaged_qty           DECIMAL(12,3) NOT NULL DEFAULT 0.000,
    reorder_level         DECIMAL(12,3) NOT NULL DEFAULT 0.000,
    reorder_qty           DECIMAL(12,3) NOT NULL DEFAULT 0.000,
    preferred_supplier_id INT UNSIGNED  NULL,
    is_active             TINYINT(1)    NOT NULL DEFAULT 1,
    created_at            DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at            DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (product_id),
    UNIQUE KEY uq_products_sku (sku),
    UNIQUE KEY uq_products_barcode (barcode),          -- also serves as the products(barcode) index
    KEY idx_products_name (name),
    CONSTRAINT chk_products_unit
        CHECK (unit IN ('pc','kg','m','bag','box','sheet','gal')),
    CONSTRAINT fk_products_parent FOREIGN KEY (parent_product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_products_category FOREIGN KEY (category_id)
        REFERENCES categories (category_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_products_supplier FOREIGN KEY (preferred_supplier_id)
        REFERENCES suppliers (supplier_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- One photo per product (JPEG, shown on the Products gallery, the product dialog and POS).
-- Kept out of `products` so lists that never show photos stay light.
CREATE TABLE product_images (
    product_id      INT UNSIGNED    NOT NULL,
    image           MEDIUMBLOB      NOT NULL,              -- JPEG, longest side at most 800 px
    updated_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (product_id),
    CONSTRAINT fk_product_images_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE CASCADE ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- The stock ledger. One row per change to products.stock_qty.
-- reference_type / reference_id point at the source document:
--   'Sale' -> sales, 'SaleReturn' -> sale_returns, 'GoodsReceipt' -> goods_receipts,
--   'StockAdjustment' -> stock_adjustments, 'DamagedStock' -> damaged_stock,
--   'SupplierReturn' -> supplier_returns, NULL for OPENING.
CREATE TABLE stock_movements (
    movement_id     BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
    product_id      INT UNSIGNED    NOT NULL,
    movement_type   ENUM('OPENING','SALE','VOID','RETURN','RECEIVE','ADJUST_IN','ADJUST_OUT','DAMAGED','SUPPLIER_RETURN') NOT NULL,
    qty_change      DECIMAL(12,3)   NOT NULL,              -- signed: + in, - out
    balance_after   DECIMAL(12,3)   NOT NULL,
    reference_type  VARCHAR(30)     NULL,
    reference_id    INT UNSIGNED    NULL,
    remarks         VARCHAR(255)    NULL,
    user_id         INT UNSIGNED    NOT NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (movement_id),
    KEY idx_stock_movements_product_created (product_id, created_at),
    KEY idx_stock_movements_reference (reference_type, reference_id),
    CONSTRAINT fk_stock_movements_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_stock_movements_user FOREIGN KEY (user_id)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE stock_adjustments (
    adjustment_id   INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    product_id      INT UNSIGNED    NOT NULL,
    qty_change      DECIMAL(12,3)   NOT NULL,              -- signed
    reason          VARCHAR(255)    NOT NULL,
    status          ENUM('Pending','Approved','Rejected') NOT NULL DEFAULT 'Pending',
    requested_by    INT UNSIGNED    NOT NULL,
    approved_by     INT UNSIGNED    NULL,                  -- the Admin who approved OR rejected it
    remarks         VARCHAR(255)    NULL,                  -- the Admin's approval / rejection remarks
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (adjustment_id),
    CONSTRAINT fk_stock_adjustments_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_stock_adjustments_requested_by FOREIGN KEY (requested_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_stock_adjustments_approved_by FOREIGN KEY (approved_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- reference_id points at the source line (no FK, it depends on source):
--   Delivery -> goods_receipt_items.gr_item_id
--   CustomerReturn -> sale_return_items.return_item_id
--   Storage -> NULL
CREATE TABLE damaged_stock (
    damage_id       INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    product_id      INT UNSIGNED    NOT NULL,
    qty             DECIMAL(12,3)   NOT NULL,
    source          ENUM('Storage','Delivery','CustomerReturn') NOT NULL,
    reason          VARCHAR(255)    NULL,
    status          ENUM('Reported','ReturnedToSupplier','WrittenOff') NOT NULL DEFAULT 'Reported',
    reference_id    INT UNSIGNED    NULL,
    reported_by     INT UNSIGNED    NOT NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (damage_id),
    CONSTRAINT fk_damaged_stock_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_damaged_stock_reported_by FOREIGN KEY (reported_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- =============================================================================
--  6.3  POS
-- =============================================================================

CREATE TABLE sales (
    sale_id         INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    invoice_no      VARCHAR(30)     NOT NULL,
    cashier_id      INT UNSIGNED    NOT NULL,
    sale_date       DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    subtotal        DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    discount_total  DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    vatable_sales   DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    vat_amount      DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    -- BIR invoice breakdown. Regular: shelf prices include VAT. VatExempt / ZeroRated: the VAT is
    -- taken out of the price (buyer certificate required) and the total is reported here instead.
    vat_type        ENUM('Regular','VatExempt','ZeroRated') NOT NULL DEFAULT 'Regular',
    vat_exempt_sales DECIMAL(12,2)  NOT NULL DEFAULT 0.00,
    zero_rated_sales DECIMAL(12,2)  NOT NULL DEFAULT 0.00,
    total           DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    amount_paid     DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    change_due      DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    payment_method  ENUM('Cash','GCash','Maya','Card') NOT NULL DEFAULT 'Cash',
    payment_ref     VARCHAR(50)     NULL,
    customer_name   VARCHAR(150)    NULL,
    customer_tin    VARCHAR(20)     NULL,                  -- buyer TIN (business buyers)
    customer_address VARCHAR(255)   NULL,
    exemption_ref   VARCHAR(50)     NULL,                  -- exemption / zero-rating certificate no.
    status          ENUM('Completed','Voided') NOT NULL DEFAULT 'Completed',
    voided_by       INT UNSIGNED    NULL,
    void_reason     VARCHAR(255)    NULL,
    PRIMARY KEY (sale_id),
    UNIQUE KEY uq_sales_invoice_no (invoice_no),
    KEY idx_sales_sale_date (sale_date),
    CONSTRAINT fk_sales_cashier FOREIGN KEY (cashier_id)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_sales_voided_by FOREIGN KEY (voided_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE sale_items (
    sale_item_id    INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    sale_id         INT UNSIGNED    NOT NULL,
    product_id      INT UNSIGNED    NOT NULL,
    qty             DECIMAL(12,3)   NOT NULL,
    unit_price      DECIMAL(12,2)   NOT NULL,
    discount        DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    line_total      DECIMAL(12,2)   NOT NULL,
    qty_returned    DECIMAL(12,3)   NOT NULL DEFAULT 0.000,
    PRIMARY KEY (sale_item_id),
    CONSTRAINT fk_sale_items_sale FOREIGN KEY (sale_id)
        REFERENCES sales (sale_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_sale_items_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE sale_returns (
    return_id       INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    return_no       VARCHAR(30)     NOT NULL,
    sale_id         INT UNSIGNED    NOT NULL,
    processed_by    INT UNSIGNED    NOT NULL,
    reason          VARCHAR(255)    NULL,
    refund_amount   DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (return_id),
    UNIQUE KEY uq_sale_returns_return_no (return_no),
    CONSTRAINT fk_sale_returns_sale FOREIGN KEY (sale_id)
        REFERENCES sales (sale_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_sale_returns_processed_by FOREIGN KEY (processed_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE sale_return_items (
    return_item_id  INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    return_id       INT UNSIGNED    NOT NULL,
    sale_item_id    INT UNSIGNED    NOT NULL,
    product_id      INT UNSIGNED    NOT NULL,
    qty             DECIMAL(12,3)   NOT NULL,
    restock         TINYINT(1)      NOT NULL DEFAULT 1,    -- 1 = back to stock, 0 = damaged
    PRIMARY KEY (return_item_id),
    CONSTRAINT fk_sale_return_items_return FOREIGN KEY (return_id)
        REFERENCES sale_returns (return_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_sale_return_items_sale_item FOREIGN KEY (sale_item_id)
        REFERENCES sale_items (sale_item_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_sale_return_items_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- =============================================================================
--  6.4  Procurement
-- =============================================================================

CREATE TABLE purchase_requests (
    pr_id           INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    pr_no           VARCHAR(30)     NOT NULL,
    requested_by    INT UNSIGNED    NOT NULL,
    source          ENUM('Manual','LowStock') NOT NULL DEFAULT 'Manual',
    status          ENUM('Draft','Pending','Approved','Rejected','Converted') NOT NULL DEFAULT 'Draft',
    remarks         VARCHAR(255)    NULL,
    approved_by     INT UNSIGNED    NULL,
    approved_at     DATETIME        NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (pr_id),
    UNIQUE KEY uq_purchase_requests_pr_no (pr_no),
    CONSTRAINT fk_purchase_requests_requested_by FOREIGN KEY (requested_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_requests_approved_by FOREIGN KEY (approved_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE purchase_request_items (
    pr_item_id             INT UNSIGNED  NOT NULL AUTO_INCREMENT,
    pr_id                  INT UNSIGNED  NOT NULL,
    product_id             INT UNSIGNED  NOT NULL,
    qty_requested          DECIMAL(12,3) NOT NULL,
    current_stock_snapshot DECIMAL(12,3) NOT NULL DEFAULT 0.000,
    PRIMARY KEY (pr_item_id),
    CONSTRAINT fk_purchase_request_items_pr FOREIGN KEY (pr_id)
        REFERENCES purchase_requests (pr_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_request_items_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE purchase_orders (
    po_id           INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    po_no           VARCHAR(30)     NOT NULL,
    pr_id           INT UNSIGNED    NULL,                  -- NULL = created directly
    supplier_id     INT UNSIGNED    NOT NULL,
    status          ENUM('Draft','ForApproval','Approved','PartiallyReceived','Received','Cancelled') NOT NULL DEFAULT 'Draft',
    order_date      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    expected_date   DATETIME        NULL,
    total_amount    DECIMAL(12,2)   NOT NULL DEFAULT 0.00,
    created_by      INT UNSIGNED    NOT NULL,
    approved_by     INT UNSIGNED    NULL,
    remarks         VARCHAR(255)    NULL,                  -- Admin approval remarks / reason it was returned to Draft
    PRIMARY KEY (po_id),
    UNIQUE KEY uq_purchase_orders_po_no (po_no),
    CONSTRAINT fk_purchase_orders_pr FOREIGN KEY (pr_id)
        REFERENCES purchase_requests (pr_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_orders_supplier FOREIGN KEY (supplier_id)
        REFERENCES suppliers (supplier_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_orders_created_by FOREIGN KEY (created_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_orders_approved_by FOREIGN KEY (approved_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE purchase_order_items (
    po_item_id      INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    po_id           INT UNSIGNED    NOT NULL,
    product_id      INT UNSIGNED    NOT NULL,
    qty_ordered     DECIMAL(12,3)   NOT NULL,
    qty_received    DECIMAL(12,3)   NOT NULL DEFAULT 0.000,  -- good qty only
    unit_cost       DECIMAL(12,2)   NOT NULL,
    line_total      DECIMAL(12,2)   NOT NULL,
    PRIMARY KEY (po_item_id),
    CONSTRAINT fk_purchase_order_items_po FOREIGN KEY (po_id)
        REFERENCES purchase_orders (po_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_purchase_order_items_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE goods_receipts (
    gr_id           INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    gr_no           VARCHAR(30)     NOT NULL,
    po_id           INT UNSIGNED    NOT NULL,
    supplier_dr_no  VARCHAR(50)     NULL,                  -- supplier delivery receipt no.
    received_by     INT UNSIGNED    NOT NULL,
    received_at     DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    remarks         VARCHAR(255)    NULL,
    PRIMARY KEY (gr_id),
    UNIQUE KEY uq_goods_receipts_gr_no (gr_no),
    CONSTRAINT fk_goods_receipts_po FOREIGN KEY (po_id)
        REFERENCES purchase_orders (po_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_goods_receipts_received_by FOREIGN KEY (received_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE goods_receipt_items (
    gr_item_id      INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    gr_id           INT UNSIGNED    NOT NULL,
    po_item_id      INT UNSIGNED    NOT NULL,
    product_id      INT UNSIGNED    NOT NULL,
    qty_received    DECIMAL(12,3)   NOT NULL,              -- good qty, posted to stock
    qty_damaged     DECIMAL(12,3)   NOT NULL DEFAULT 0.000, -- goes to damaged_stock
    unit_cost       DECIMAL(12,2)   NOT NULL,
    PRIMARY KEY (gr_item_id),
    CONSTRAINT fk_goods_receipt_items_gr FOREIGN KEY (gr_id)
        REFERENCES goods_receipts (gr_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_goods_receipt_items_po_item FOREIGN KEY (po_item_id)
        REFERENCES purchase_order_items (po_item_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_goods_receipt_items_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE supplier_returns (
    sret_id         INT UNSIGNED    NOT NULL AUTO_INCREMENT,
    sret_no         VARCHAR(30)     NOT NULL,
    supplier_id     INT UNSIGNED    NOT NULL,
    damage_id       INT UNSIGNED    NULL,
    product_id      INT UNSIGNED    NOT NULL,
    qty             DECIMAL(12,3)   NOT NULL,
    reason          VARCHAR(255)    NULL,
    created_by      INT UNSIGNED    NOT NULL,
    created_at      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (sret_id),
    UNIQUE KEY uq_supplier_returns_sret_no (sret_no),
    CONSTRAINT fk_supplier_returns_supplier FOREIGN KEY (supplier_id)
        REFERENCES suppliers (supplier_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_supplier_returns_damage FOREIGN KEY (damage_id)
        REFERENCES damaged_stock (damage_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_supplier_returns_product FOREIGN KEY (product_id)
        REFERENCES products (product_id) ON DELETE RESTRICT ON UPDATE CASCADE,
    CONSTRAINT fk_supplier_returns_created_by FOREIGN KEY (created_by)
        REFERENCES users (user_id) ON DELETE RESTRICT ON UPDATE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- End of schema. Next: run 02_seed.sql.
