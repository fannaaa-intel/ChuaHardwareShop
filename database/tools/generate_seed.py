"""
Generates database/02_seed.sql for Chua Hardware Shop.

    python database/tools/generate_seed.py

The output is deterministic (fixed random seed). All dates in the SQL are written
relative to CURDATE()/NOW() at import time, so the dashboards always show
"the last 30 days" no matter when the file is imported.

The generator replays every stock event in time order (opening, receipts, sales,
voids, returns, adjustments, damage) so that:
  * products.stock_qty   = SUM(stock_movements.qty_change) for that product
  * stock_movements.balance_after is the true running balance
  * products.damaged_qty = damaged units still on hand
  * purchase_request_items.current_stock_snapshot = stock at the PR's time
"""
import io
import math
import os
import random
from decimal import Decimal as D, ROUND_HALF_UP

random.seed(20261209)

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "02_seed.sql")
PHOTOS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "products")

# Product photos (products/ folder) -> product_images. Box = crop (left, top, right, bottom) in the source photo;
# the 12 PVC fittings are cut out of one poster. Every seeded product has a photo; products added later without
# one show a placeholder tile in the app.
F = "01-pvc-pipe-fittings.png"
PHOTO_MAP = {
    21: (F, (112, 200, 228, 305)), 22: (F, (248, 196, 348, 290)), 23: (F, (248, 196, 348, 290)),
    24: (F, (126, 430, 210, 532)), 25: (F, (362, 168, 460, 285)), 26: (F, (496, 175, 610, 290)),
    27: (F, (250, 315, 350, 405)), 28: (F, (124, 318, 218, 410)), 29: (F, (512, 312, 600, 405)),
    30: (F, (370, 310, 478, 405)), 31: (F, (512, 426, 598, 532)), 32: (F, (246, 428, 350, 530)),
    33: (F, (372, 424, 466, 530)),
    34: ("04-pe-water-pipe-rolls.png", None),
    35: ("02-polyethylene-water-tank.png", None), 36: ("02-polyethylene-water-tank.png", None),
    37: ("03-coco-lumber.png", None), 38: ("03-coco-lumber.png", None), 39: ("03-coco-lumber.png", None),
    9: ("05-common-wire-nails.png", None), 40: ("05-common-wire-nails.png", None), 41: ("05-common-wire-nails.png", None),
    42: ("06-self-tapping-screws.png", None),
    43: ("07-work-gloves.png", None),
    44: ("08-hacksaw.png", (0, 230, 486, 458)), 45: ("08-hacksaw.png", (0, 230, 486, 458)),
    # Original 20 products: free-licensed photos from Wikimedia Commons (credits in products/README.md)
    1: ("09-portland-cement.jpg", None), 2: ("10-washed-sand.jpg", None), 3: ("11-gravel.jpg", None),
    4: ("12-concrete-hollow-block.jpg", None),
    5: ("13-deformed-steel-bars.jpg", None), 6: ("13-deformed-steel-bars.jpg", None), 7: ("13-deformed-steel-bars.jpg", None),
    8: ("14-tie-wire.jpg", None),
    10: ("15-pvc-pipe.jpg", None), 11: ("15-pvc-pipe.jpg", None), 12: ("15-pvc-pipe.jpg", None),
    13: ("16-teflon-tape.jpg", None), 14: ("17-gate-valve.jpg", None), 15: ("18-electrical-wire.jpg", None),
    16: ("19-duplex-outlet.jpg", None), 17: ("20-led-bulb.jpg", None), 18: ("21-latex-paint.jpg", None),
    19: ("22-enamel-paint.jpg", None), 20: ("23-claw-hammer.jpg", None),
}


def photo_jpeg(name, box):
    """JPEG bytes for the app: cut-outs get a white margin (4:3), everything is at most 800 px."""
    from PIL import Image
    im = Image.open(os.path.join(PHOTOS, name)).convert("RGB")
    if box:
        im = im.crop(box)
        if name == F:   # pad the small cut-outs onto a white 4:3 canvas so nothing is cropped in the gallery
            w, h = im.size
            cw = max(w, int(h * 4 / 3)) + 40
            ch = int(cw * 3 / 4)
            canvas = Image.new("RGB", (cw, ch), "white")
            canvas.paste(im, ((cw - w) // 2, (ch - h) // 2))
            im = canvas
    im.thumbnail((800, 800))
    buf = io.BytesIO()
    im.save(buf, "JPEG", quality=85, optimize=True)
    return buf.getvalue()

# BCrypt cost 11 (generated with BCrypt.Net-Next, verified)
HASH_ADMIN = "$2a$11$MyHiVbTrsPrIoIkXJiH/aeocNBGb5tBCrcUmSI3gA/zpx2Jvj8BmS"   # admin123
HASH_PASS = "$2a$11$fC1qw7VGNHSO8hFU98ocwOQMrU196Kgqv6aIRdwjC33Ectsgs.0UW"    # pass123
HASH_PIN = "$2a$11$KzGrg4LPdX9ebOtpp4FxNOd7m1IE82RLkkHl5remWwZbVIS/lRW7a"     # Admin PIN 1234 (voids)

ADMIN, CASHIER, CLERK, PROC = 1, 2, 3, 4
OPENING_DAY = -150          # opening balances are posted 150 days ago
SALES_DAYS = 30             # sales for today and the 29 days before it


def money(x):
    return D(x).quantize(D("0.01"), rounding=ROUND_HALF_UP)


def qty(x):
    return D(x).quantize(D("0.001"), rounding=ROUND_HALF_UP)


def sq(s):
    """SQL string literal (or NULL)."""
    if s is None:
        return "NULL"
    return "'" + str(s).replace("\\", "\\\\").replace("'", "''") + "'"


def ts(day, sec):
    """SQL datetime expression. day <= 0 (0 = today); sec = seconds after midnight.
    Today's events are placed before NOW() so nothing is dated in the future."""
    if day == 0:
        back = max(60, 7 * 3600 - sec)  # sec in [0, 7h) -> 7h..0 before now
        return f"GREATEST(TIMESTAMP(CURDATE()), NOW() - INTERVAL {back} SECOND)"
    if day > 0:
        return f"TIMESTAMP(CURDATE() + INTERVAL {day} DAY, '{sec // 3600:02d}:{sec % 3600 // 60:02d}:00')"
    return f"TIMESTAMP(CURDATE() - INTERVAL {-day} DAY, '{sec // 3600:02d}:{sec % 3600 // 60:02d}:{sec % 60:02d}')"


def hm(h, m=0):
    return h * 3600 + m * 60


def ean13(body12):
    s = sum(int(c) * (3 if i % 2 else 1) for i, c in enumerate(body12))
    return body12 + str((10 - s % 10) % 10)


def docno(prefix, n):
    return f"CONCAT('{prefix}', YEAR(CURDATE()), '-', LPAD({n}, 4, '0'))"


def invno(n, when):
    """Sales invoices carry the sale date, like NumberSeries.vb: INV-20261209-0283."""
    return f"CONCAT('INV-', DATE_FORMAT({when}, '%Y%m%d'), '-', LPAD({n}, 4, '0'))"


# ---------------------------------------------------------------------------
# Master data
# ---------------------------------------------------------------------------
CATEGORIES = ["Cement & Aggregates", "Steel & Rebar", "Plumbing", "Electrical", "Paints", "Tools",
              "Lumber & Wood", "Safety Gear"]

SUPPLIERS = [
    # name, contact, phone, email, address, terms
    ("Cagayan Valley Builders Supply", "Ramon Aquino", "0917 555 0101", "sales@cvbuilders.example",
     "Maharlika Highway, Tuguegarao City, Cagayan", "30 days"),
    ("Northern Luzon Steel & Hardware Trading", "Lorna Bautista", "0918 555 0202", "orders@nlsteel.example",
     "National Highway, Laoag City, Ilocos Norte", "15 days"),
    ("Aparri Electrical & Paint Center", "Victor Tan", "0927 555 0303", "aepc@aepc.example",
     "Macanaya, Aparri, Cagayan", "COD"),
]

# id, sku, barcode?, name, parent, variant, cat, unit, cost, sell, reorder_lvl, reorder_qty,
# supplier, sales weight, qty style, target final stock
P = [
    (1, "CEM-PC40", True, "Portland Cement Type 1 40 kg", None, None, 1, "bag", "235.00", "265.00", 50, 200, 1, 10, "bag", 18),
    (2, "AGG-SAND", False, "Washed Sand (per sack)", None, None, 1, "bag", "60.00", "85.00", 30, 100, 1, 5, "bag6", 64),
    (3, "AGG-GRV34", False, "Gravel 3/4 in (per sack)", None, None, 1, "bag", "70.00", "95.00", 30, 100, 1, 5, "bag6", 58),
    (4, "CHB-4IN", False, "Concrete Hollow Block 4 in", None, None, 1, "pc", "13.00", "16.00", 300, 1000, 1, 6, "chb", 940),
    (5, "RB-10MM", False, "Deformed Bar 10 mm x 6 m", None, "10 mm", 2, "pc", "165.00", "195.00", 40, 100, 2, 6, "rebar", 96),
    (6, "RB-12MM", False, "Deformed Bar 12 mm x 6 m", 5, "12 mm", 2, "pc", "235.00", "275.00", 30, 80, 2, 5, "rebar", 71),
    (7, "RB-16MM", False, "Deformed Bar 16 mm x 6 m", 5, "16 mm", 2, "pc", "420.00", "485.00", 15, 40, 2, 2, "rebar", 33),
    (8, "TW-16", False, "Tie Wire #16", None, None, 2, "kg", "85.00", "110.00", 20, 50, 2, 6, "kg", 47.5),
    (9, "CWN-4IN", False, "Common Wire Nails 4 in", None, "4 in", 2, "kg", "78.00", "98.00", 25, 60, 2, 7, "kg", 61),
    (10, "PVC-12-3M", True, "PVC Pipe 1/2 in x 3 m", None, "1/2 in", 3, "pc", "95.00", "125.00", 30, 60, 2, 5, "pc", 72),
    (11, "PVC-34-3M", True, "PVC Pipe 3/4 in x 3 m", 10, "3/4 in", 3, "pc", "135.00", "170.00", 20, 40, 2, 3, "pc", 41),
    (12, "PVC-1-3M", True, "PVC Pipe 1 in x 3 m", 10, "1 in", 3, "pc", "190.00", "235.00", 15, 30, 2, 2, "pc", 28),
    (13, "PLM-TEF", True, "Teflon Tape 1/2 in x 10 m", None, None, 3, "pc", "12.00", "20.00", 30, 100, 2, 6, "pcs", 8),
    (14, "PLM-GV12", True, "Gate Valve 1/2 in Brass", None, None, 3, "pc", "210.00", "265.00", 8, 15, 2, 2, "pc1", 21),
    (15, "ELE-THHN35", False, "THHN Stranded Wire 3.5 mm² (per meter)", None, None, 4, "m", "28.00", "38.00", 150, 300, 3, 5, "m", 412),
    (16, "ELE-DCO", True, "Duplex Convenience Outlet", None, None, 4, "pc", "75.00", "105.00", 20, 40, 3, 4, "pc", 46),
    (17, "ELE-LED9W", True, "LED Bulb 9W Daylight", None, None, 4, "pc", "65.00", "95.00", 30, 100, 3, 6, "pc", 88),
    (18, "PNT-LTX-W4", True, "Latex Paint White 4 L", None, None, 5, "gal", "680.00", "820.00", 8, 24, 3, 3, "gal", 3),
    (19, "PNT-QDE-B1", True, "Quick-Dry Enamel Black 1 L", None, None, 5, "pc", "245.00", "310.00", 10, 24, 3, 3, "pc1", 23),
    (20, "TL-HAM16", True, "Claw Hammer 16 oz Steel Handle", None, None, 6, "pc", "280.00", "365.00", 5, 10, 2, 2, "pc1", 12),
    # ---- Expanded catalogue (#21+). Prices checked against PH retail listings (Dec 2026).
    # Blue PVC water fittings, 1/2 in unless stated (sold loose per piece)
    (21, "PVC-CPL-12", False, "Blue PVC Coupling 1/2 in", None, None, 3, "pc", "7.00", "10.00", 30, 100, 2, 5, "fit", 85),
    (22, "PVC-ELB-12", False, "Blue PVC Elbow 90° 1/2 in", None, "1/2 in", 3, "pc", "8.50", "12.00", 40, 150, 2, 6, "fit", 120),
    (23, "PVC-ELB-34", False, "Blue PVC Elbow 90° 3/4 in", 22, "3/4 in", 3, "pc", "12.00", "18.00", 25, 100, 2, 3, "fit", 64),
    (24, "PVC-E45-12", False, "Blue PVC Elbow 45° 1/2 in", None, None, 3, "pc", "10.00", "15.00", 15, 50, 2, 2, "fit", 38),
    (25, "PVC-TEE-12", False, "Blue PVC Tee 1/2 in", None, None, 3, "pc", "10.50", "15.00", 30, 100, 2, 4, "fit", 77),
    (26, "PVC-TTE-12", False, "Blue PVC Threaded Tee 1/2 in (Female Thread)", None, None, 3, "pc", "13.00", "18.00", 15, 50, 2, 2, "fit", 33),
    (27, "PVC-TEL-12", False, "Blue PVC Threaded Elbow 1/2 in (Female Thread)", None, None, 3, "pc", "11.00", "15.00", 20, 60, 2, 3, "fit", 46),
    (28, "PVC-CAP-12", False, "Blue PVC Cap 1/2 in", None, None, 3, "pc", "6.50", "10.00", 20, 60, 2, 2, "fit", 52),
    (29, "PVC-PLG-12", False, "Blue PVC Plug 1/2 in (Male Thread)", None, None, 3, "pc", "6.50", "10.00", 15, 50, 2, 2, "fit", 41),
    (30, "PVC-MA-12", False, "Blue PVC Male Adaptor 1/2 in", None, None, 3, "pc", "7.00", "10.00", 30, 100, 2, 4, "fit", 69),
    (31, "PVC-FA-12", False, "Blue PVC Female Adaptor 1/2 in", None, None, 3, "pc", "8.00", "12.00", 25, 80, 2, 3, "fit", 58),
    (32, "PVC-UNP-12", False, "Blue PVC Union Patente 1/2 in", None, None, 3, "pc", "38.00", "55.00", 10, 30, 2, 2, "pc1", 22),
    (33, "PVC-BV-12", True, "PVC Ball Valve 1/2 in (Red Handle)", None, None, 3, "pc", "60.00", "85.00", 10, 30, 2, 2, "pc1", 26),
    # Black polyethylene water line, cut from 100 m rolls
    (34, "PE-12-SDR11", False, "PE Water Pipe 1/2 in SDR-11 Black (per meter)", None, None, 3, "m", "12.50", "18.00", 100, 300, 2, 3, "m", 260),
    # Polyethylene water storage tanks (vertical)
    (35, "TNK-PE-500", True, "Bestank Polyethylene Water Tank 500 L", None, "500 L", 3, "pc", "4600.00", "5450.00", 2, 4, 1, 1, "tank", 5),
    (36, "TNK-PE-1000", True, "Bestank Polyethylene Water Tank 1000 L", 35, "1000 L", 3, "pc", "8350.00", "9850.00", 2, 4, 1, 2, "tank", 4),
    # Coco lumber, 10 ft lengths
    (37, "LBR-CC-2X2", False, "Coco Lumber 2 x 2 in x 10 ft", None, "2 x 2 in", 7, "pc", "92.00", "120.00", 40, 150, 1, 4, "lumber", 118),
    (38, "LBR-CC-2X3", False, "Coco Lumber 2 x 3 in x 10 ft", 37, "2 x 3 in", 7, "pc", "165.00", "210.00", 30, 100, 1, 4, "lumber", 86),
    (39, "LBR-CC-2X4", False, "Coco Lumber 2 x 4 in x 10 ft", 37, "2 x 4 in", 7, "pc", "225.00", "280.00", 30, 100, 1, 4, "lumber", 74),
    # More nail sizes (variations of #9) and screws
    (40, "CWN-2IN", False, "Common Wire Nails 2 in", 9, "2 in", 2, "kg", "86.00", "108.00", 20, 50, 2, 4, "kg", 44),
    (41, "CWN-3IN", False, "Common Wire Nails 3 in", 9, "3 in", 2, "kg", "82.00", "102.00", 20, 50, 2, 4, "kg", 52.5),
    (42, "SCR-ST3519", True, "Lotus Self-Tapping Screw ST3.5 x 19 mm Pan Head (50 pcs/pack)", None, None, 2, "pc", "48.00", "65.00", 10, 30, 2, 3, "pcs", 27),
    # Safety gear and hand tools
    (43, "SFT-GLV-XL", True, "Ingco Work Gloves Synthetic Leather XL (pair)", None, None, 8, "pc", "175.00", "235.00", 6, 12, 2, 3, "pc1", 14),
    (44, "TL-HKS12", True, "Hacksaw Frame 12 in (300 mm) with 24 TPI Blade", None, None, 6, "pc", "185.00", "245.00", 4, 10, 2, 2, "pc1", 9),
    (45, "TL-HKB12", True, "Hacksaw Blade 12 in 24 TPI HSS", None, None, 6, "pc", "25.00", "38.00", 15, 50, 2, 2, "pcs", 41),
]
PROD = {}
for row in P:
    (pid, sku, has_bc, name, parent, variant, cat, unit, cost, sell, rl, rq, sup, w, style, target) = row
    PROD[pid] = dict(id=pid, sku=sku, barcode=ean13(f"480{7000000 + pid * 1373:07d}{pid % 10:02d}") if has_bc else None,
                     name=name, parent=parent, variant=variant, cat=cat, unit=unit, cost=money(cost),
                     sell=money(sell), rl=qty(rl), rq=qty(rq), sup=sup, w=w, style=style, target=qty(target))
LOW_STOCK = {1, 13, 18}   # cement, teflon tape, latex paint end below reorder level


def sale_qty(style, rng=random):
    if style == "bag":
        return qty(rng.choice([1, 1, 2, 2, 3, 4, 5, 5, 10]))
    if style == "bag6":
        return qty(rng.randint(1, 6))
    if style == "chb":
        return qty(rng.choice([10, 20, 25, 30, 50, 50, 100]))
    if style == "rebar":
        return qty(rng.choice([1, 2, 2, 4, 5, 6, 10]))
    if style == "kg":
        return qty(rng.choice(["0.5", "1", "1", "1.5", "2", "2.5", "3", "5"]))
    if style == "m":
        return qty(rng.choice([5, 10, 10, 15, 20, 25, 30, "7.5", 50]))
    if style == "gal":
        return qty(rng.choice([1, 1, 1, 2]))
    if style == "pc1":
        return qty(rng.choice([1, 1, 1, 2]))
    if style == "pcs":
        return qty(rng.choice([1, 1, 2, 3, 5]))
    if style == "fit":
        return qty(rng.choice([1, 1, 2, 2, 3, 4, 5, 6, 10]))
    if style == "tank":
        return qty(1)
    if style == "lumber":
        return qty(rng.choice([1, 2, 4, 5, 6, 10, 12, 20]))
    return qty(rng.choice([1, 1, 2, 2, 3, 4, 6]))


# ---------------------------------------------------------------------------
# Event model.  Every stock change is an event with a sort key (day, sec, seq).
# ---------------------------------------------------------------------------
events = []          # dicts with key, kind, plus data
_seq = [0]


def ev(day, sec, kind, **data):
    _seq[0] += 1
    e = dict(key=(day, sec, _seq[0]), day=day, sec=sec, kind=kind, **data)
    events.append(e)
    return e


audit = []           # (day, sec, user, module, action, details)


def log(day, sec, user, module, action, details):
    audit.append(((day, sec, len(audit)), user, module, action, details))


# ---- users / setup audit ---------------------------------------------------
log(OPENING_DAY - 1, hm(9), ADMIN, "Admin", "Create User", "Created user cashier1 (Cashier)")
log(OPENING_DAY - 1, hm(9, 2), ADMIN, "Admin", "Create User", "Created user clerk1 (InventoryClerk)")
log(OPENING_DAY - 1, hm(9, 4), ADMIN, "Admin", "Create User", "Created user procurement1 (ProcurementOfficer)")
log(OPENING_DAY - 1, hm(9, 10), ADMIN, "Admin", "Update Settings", "Store information, VAT 12%, default reorder level 10")
log(OPENING_DAY, hm(7, 30), ADMIN, "Inventory", "Opening Stock", f"Posted opening balances for {len(PROD)} products")

# ---- opening ----------------------------------------------------------------
for pid in PROD:
    ev(OPENING_DAY, hm(7, 30), "opening", pid=pid)

# ---- procurement --------------------------------------------------------------
prs, pr_items, pos, po_items, grs, gr_items = [], [], [], [], [], []


def add_pr(day, sec, by, source, status, remarks, lines, appr_day=None):
    pr_id = len(prs) + 1
    pr = dict(id=pr_id, day=day, sec=sec, by=by, source=source, status=status, remarks=remarks,
              approved_by=None, appr=None)
    if status in ("Approved", "Converted", "Rejected"):
        pr["approved_by"] = ADMIN
        pr["appr"] = (appr_day if appr_day is not None else day, sec + 3600)
    prs.append(pr)
    for pid, q in lines:
        item = dict(id=len(pr_items) + 1, pr=pr_id, pid=pid, q=qty(q), snap=None)
        pr_items.append(item)
        ev(day, sec, "snapshot", item=item)
    mod = "Inventory" if source == "LowStock" else "Procurement"
    log(day, sec, by, mod, "Create PR", f"PR #{pr_id} ({source}), {len(lines)} item(s)")
    if pr["appr"]:
        verb = "Reject PR" if status == "Rejected" else "Approve PR"
        log(pr["appr"][0], pr["appr"][1], ADMIN, "Admin", verb, f"PR #{pr_id}")
    return pr_id


def add_po(day, sec, sup, status, lines, pr=None, expected=None, old_cost=False):
    po_id = len(pos) + 1
    items = []
    for pid, q in lines:
        c = PROD[pid]["cost"]
        uc = money(c * D("0.96")) if old_cost else c
        it = dict(id=len(po_items) + 1, po=po_id, pid=pid, q=qty(q), rec=qty(0), uc=uc, lt=money(uc * qty(q)))
        po_items.append(it)
        items.append(it)
    po = dict(id=po_id, day=day, sec=sec, sup=sup, status=status, pr=pr,
              expected=expected if expected is not None else day + 3,
              total=sum((i["lt"] for i in items), D("0")), created_by=PROC if day > -60 else ADMIN,
              approved_by=ADMIN if status in ("Approved", "PartiallyReceived", "Received") else None,
              items=items)
    pos.append(po)
    log(day, sec, po["created_by"], "Procurement", "Create PO", f"PO #{po_id}, supplier #{sup}, total {po['total']}")
    if po["approved_by"]:
        log(day, sec + 1800, ADMIN, "Admin", "Approve PO", f"PO #{po_id}")
    if status == "Cancelled":
        log(day + 1, hm(9), ADMIN, "Admin", "Cancel PO", f"PO #{po_id} cancelled - supplier out of stock")
    return po


def add_gr(po, day, sec, lines, remarks=None):
    """lines: list of (product_id, good, damaged)"""
    gr_id = len(grs) + 1
    gr = dict(id=gr_id, po=po["id"], day=day, sec=sec, dr=f"DR-{random.randint(10000, 99999)}",
              by=PROC if day > -60 else ADMIN, remarks=remarks)
    grs.append(gr)
    for pid, good, dmg in lines:
        poi = next(i for i in po["items"] if i["pid"] == pid)
        poi["rec"] = qty(poi["rec"] + qty(good))
        gi = dict(id=len(gr_items) + 1, gr=gr_id, poi=poi["id"], pid=pid, good=qty(good), dmg=qty(dmg), uc=poi["uc"])
        gr_items.append(gi)
        ev(day, sec, "receive", pid=pid, q=qty(good), gr=gr_id, user=gr["by"])
        if gi["dmg"] > 0:
            gi["damage"] = add_damage(day, sec + 60, pid, gi["dmg"], "Delivery",
                                      "Damaged on arrival", gr["by"], ref=gi["id"])
    log(day, sec, gr["by"], "Procurement", "Receive Goods", f"GR #{gr_id} for PO #{po['id']}, {len(lines)} line(s)")
    return gr


damages, sup_returns, adjustments = [], [], []


def add_damage(day, sec, pid, q, source, reason, by, ref=None, status="Reported", moves_stock=False):
    d = dict(id=len(damages) + 1, pid=pid, q=qty(q), source=source, reason=reason, status=status,
             ref=ref, by=by, day=day, sec=sec)
    damages.append(d)
    # Storage damage moves units from stock_qty to damaged_qty (DAMAGED movement).
    # Delivery / customer-return damage never entered stock_qty: damaged_qty only.
    ev(day, sec, "damage", dmg=d, moves_stock=moves_stock)
    log(day, sec, by, "Inventory", "Report Damage", f"Damage #{d['id']}: {q} x product #{pid} ({source})")
    return d


def add_adjust(day, sec, pid, q, reason, status, by=CLERK):
    a = dict(id=len(adjustments) + 1, pid=pid, q=qty(q), reason=reason, status=status, by=by,
             appr=ADMIN if status != "Pending" else None, day=day, sec=sec)
    adjustments.append(a)
    log(day, sec, by, "Inventory", "Request Adjustment", f"Adjustment #{a['id']}: {q} x product #{pid}")
    if status == "Approved":
        ev(day, sec + 1800, "adjust", adj=a)
        log(day, sec + 1800, ADMIN, "Admin", "Approve Adjustment", f"Adjustment #{a['id']}")
    elif status == "Rejected":
        log(day, sec + 1800, ADMIN, "Admin", "Reject Adjustment", f"Adjustment #{a['id']}")
    return a


# Older restocks (one per month) so the monthly purchases chart has history.
# New catalogue items (#21+) ride on these existing orders so PO/GR numbers stay as documented.
NEW_PO1 = [(35, 5), (36, 3), (37, 60), (38, 60), (39, 60)]
NEW_PO2 = [(21, 120), (22, 80), (23, 80), (24, 30), (25, 50), (26, 50), (27, 70), (28, 40), (29, 40),
           (30, 100), (31, 70), (32, 25), (33, 25), (34, 300), (40, 30), (41, 40), (42, 20), (43, 10),
           (44, 6), (45, 30)]
po = add_po(-140, hm(9), 1, "Received", [(1, 100), (2, 80), (3, 80), (4, 800)] + NEW_PO1, old_cost=True)
add_gr(po, -137, hm(10), [(1, 100, 0), (2, 80, 0), (3, 80, 0), (4, 800, 0)] + [(p, q, 0) for p, q in NEW_PO1])
po = add_po(-110, hm(9), 2, "Received",
            [(5, 150), (6, 120), (7, 40), (8, 50), (9, 80), (10, 60), (11, 40), (12, 30), (13, 40), (14, 20), (20, 15)]
            + NEW_PO2, old_cost=True)
add_gr(po, -106, hm(14), [(5, 150, 0), (6, 120, 0), (7, 40, 0), (8, 50, 0), (9, 80, 0), (10, 60, 0),
                          (11, 40, 0), (12, 30, 0), (13, 40, 0), (14, 20, 0), (20, 15, 0)]
       + [(p, q, 0) for p, q in NEW_PO2])
po = add_po(-80, hm(9), 3, "Received", [(15, 600), (16, 60), (17, 120), (18, 10), (19, 40)], old_cost=True)
add_gr(po, -77, hm(11), [(15, 600, 0), (16, 60, 0), (17, 120, 0), (18, 10, 0), (19, 40, 0)])
po = add_po(-50, hm(9), 1, "Received", [(4, 600), (2, 60), (3, 60)], old_cost=True)
add_gr(po, -47, hm(10), [(4, 600, 0), (2, 60, 0), (3, 60, 0)])

# Last 30 days: the full PR -> PO -> GR flow in every status.
pr1 = add_pr(-27, hm(8, 30), CLERK, "LowStock", "Converted", "Auto-filled from Low Stock list",
             [(5, 100), (8, 40), (9, 60)])
po = add_po(-26, hm(9), 2, "Received", [(5, 100), (8, 40), (9, 60)], pr=pr1)
add_gr(po, -22, hm(10, 30), [(5, 100, 0), (8, 40, 0), (9, 60, 0)])

po = add_po(-28, hm(10), 2, "Cancelled", [(12, 20), (7, 20)])

pr2 = add_pr(-19, hm(9), CLERK, "Manual", "Converted", "Restock electrical for school project orders",
             [(17, 100), (16, 40), (15, 300)])
po = add_po(-18, hm(10), 3, "PartiallyReceived", [(17, 100), (16, 40), (15, 300)], pr=pr2)
gr = add_gr(po, -15, hm(13), [(17, 95, 5), (16, 40, 0), (15, 300, 0)], remarks="5 LED bulbs broken in transit")
po6 = po
pr5 = add_pr(-12, hm(9), CLERK, "Manual", "Rejected", "Request for 16 mm bars", [(7, 50)])

po = add_po(-9, hm(9), 1, "Received", [(2, 40), (3, 40), (4, 500), (39, 50), (37, 40)])
add_gr(po, -7, hm(10), [(2, 40, 0), (3, 40, 0), (4, 500, 0), (39, 50, 0), (37, 40, 0)])
pr4 = add_pr(-6, hm(15), CLERK, "Manual", "Approved", "Hammers and tie wire for contractor order",
             [(20, 10), (8, 30)])
po = add_po(-5, hm(9), 2, "PartiallyReceived", [(10, 50), (11, 30), (14, 15), (20, 10), (22, 100), (25, 80)],
            expected=1)
add_gr(po, -3, hm(11), [(10, 50, 0), (14, 15, 0), (22, 100, 0), (25, 80, 0)],
       remarks="3/4 in pipes and hammers to follow")
po = add_po(-2, hm(10), 3, "Approved", [(18, 24), (19, 24)], expected=3)
po = add_po(-1, hm(14), 1, "ForApproval", [(1, 200)], expected=5)
pr3 = add_pr(-1, hm(16), CLERK, "LowStock", "Pending", "Auto-filled from Low Stock list", [(13, 100)])
pr6 = add_pr(0, hm(1), CLERK, "Manual", "Draft", "Draft - paint restock", [(18, 24)])

# Replacement for the 5 broken LED bulbs completes PO #6.
add_gr(po6, -10, hm(14), [(17, 5, 0)], remarks="Replacement for damaged units")
po6["status"] = "Received"

# Delivery damage on GR -> returned to supplier.
d_led = gr_items[[g["gr"] for g in gr_items].index(gr["id"])]["damage"]
SRET_DAY = -14
sup_returns.append(dict(id=1, sup=3, dmg=d_led, pid=17, q=qty(5), reason="Broken in transit - for replacement",
                        by=PROC, day=SRET_DAY, sec=hm(9)))
ev(SRET_DAY, hm(9), "supplier_return_damaged", dmg=d_led)
log(SRET_DAY, hm(9), PROC, "Procurement", "Supplier Return", "Returned 5 x product #17 to supplier #3")

# Storage damage, adjustments
d1 = add_damage(-24, hm(16), 1, 3, "Storage", "Hardened due to moisture", CLERK, moves_stock=True)
ev(-23, hm(9), "writeoff", dmg=d1)
log(-23, hm(9), ADMIN, "Inventory", "Write Off Damage", f"Damage #{d1['id']} written off")
add_damage(-13, hm(15), 19, 2, "Storage", "Dented cans, leaking", CLERK, moves_stock=True)
add_adjust(-20, hm(17), 9, "2.5", "Physical count variance (+)", "Approved")
add_adjust(-11, hm(17), 4, -12, "Breakage during handling - physical count", "Approved")
add_adjust(-8, hm(17), 12, 5, "Found extra stock in bodega", "Rejected")
add_adjust(-1, hm(17), 8, "-1.5", "Physical count shortage", "Pending")

# ---------------------------------------------------------------------------
# Sales (last 30 days)
# ---------------------------------------------------------------------------
CUSTOMERS = ["J. Dela Cruz", "R. Mendoza", "L. Pascual", "M. Agustin", "C. Domingo", "A. Ramos", "E. Valdez"]
sales, sale_items = [], []
pids = [p for p in PROD if p <= 20]          # main stream: original 20 products only
weights = [PROD[p]["w"] for p in pids]

for day in range(-(SALES_DAYS - 1), 1):
    dow = (day + 700) % 7   # not a real weekday; just varies volume through the week
    n = random.randint(4, 7) if dow == 0 else random.randint(10, 15) if dow == 6 else random.randint(7, 12)
    if day == 0:
        secs = sorted(random.sample(range(hm(0, 10), hm(6, 50)), n))   # spread over the 7 hours before now
    else:
        secs = sorted(random.sample(range(hm(7, 30), hm(18)), n))
    for sec in secs:
        sid = len(sales) + 1
        chosen = []
        for _ in range(random.choice([1, 1, 2, 2, 3, 4])):
            p = random.choices(pids, weights)[0]
            if p not in chosen:
                chosen.append(p)
        lines = []
        for p in chosen:
            q = sale_qty(PROD[p]["style"])
            price = PROD[p]["sell"]
            gross = money(price * q)
            disc = money(round(float(gross) * random.uniform(0.03, 0.08))) if random.random() < 0.07 and gross >= 300 else money(0)
            it = dict(id=len(sale_items) + 1, sale=sid, pid=p, q=q, price=price, disc=disc,
                      lt=money(gross - disc), ret=qty(0))
            sale_items.append(it)
            lines.append(it)
        subtotal = sum((money(i["price"] * i["q"]) for i in lines), D("0"))
        disc_total = sum((i["disc"] for i in lines), D("0"))
        total = money(subtotal - disc_total)
        vatable = money(total / D("1.12"))
        method = random.choices(["Cash", "GCash", "Maya", "Card"], [70, 18, 7, 5])[0]
        if method == "Cash":
            opts = sorted({D(math.ceil(total / x) * x) for x in (1, 20, 50, 100, 500, 1000)})
            paid = money(random.choice(opts[:3]))
            ref = None
        else:
            paid = total
            ref = {"GCash": lambda: str(random.randint(10 ** 12, 10 ** 13 - 1)),
                   "Maya": lambda: "MY" + str(random.randint(10 ** 9, 10 ** 10 - 1)),
                   "Card": lambda: f"APPR-{random.randint(100000, 999999)}"}[method]()
        cashier = ADMIN if random.random() < 0.15 else CASHIER
        s = dict(id=sid, day=day, sec=sec, cashier=cashier, subtotal=subtotal, disc=disc_total, vatable=vatable,
                 vat=money(total - vatable), total=total, paid=paid, change=money(paid - total), method=method,
                 ref=ref, cust=random.choice(CUSTOMERS) if random.random() < 0.15 else None,
                 status="Completed", voided_by=None, void_reason=None, items=lines)
        sales.append(s)
        ev(day, sec, "sale", sale=s)
        s["log"] = len(audit)
        log(day, sec, cashier, "POS", "Complete Sale", f"Sale #{sid}, total {total}, {method}")

# ---- Expanded catalogue (#21+) in the same sales ---------------------------------
# A separate RNG adds these lines, so the main random stream (and so every sale, invoice
# no., void, return, PR and PO the docs refer to) is unchanged. Customers buying PVC pipe
# usually pick up fittings; other sales sometimes add one of the new items.
rng2 = random.Random(20261210)
PVC_PIPES = {10, 11, 12}
FITTINGS = list(range(21, 34))
NEW = [p for p in PROD if p > 20]
for s in sales:
    if any(i["pid"] in PVC_PIPES for i in s["items"]) and rng2.random() < 0.8:
        picks = rng2.choices(FITTINGS, [PROD[p]["w"] for p in FITTINGS], k=rng2.choice([1, 2, 2, 3, 4]))
    elif rng2.random() < 0.4:
        picks = rng2.choices(NEW, [PROD[p]["w"] for p in NEW])
    else:
        continue
    for p in picks:
        if any(i["pid"] == p for i in s["items"]):
            continue
        q = sale_qty(PROD[p]["style"], rng2)
        it = dict(id=len(sale_items) + 1, sale=s["id"], pid=p, q=q, price=PROD[p]["sell"], disc=money(0),
                  lt=money(PROD[p]["sell"] * q), ret=qty(0))
        sale_items.append(it)
        s["items"].append(it)
    s["subtotal"] = sum((money(i["price"] * i["q"]) for i in s["items"]), D("0"))
    s["total"] = total = money(s["subtotal"] - s["disc"])
    s["vatable"] = money(total / D("1.12"))
    s["vat"] = money(total - s["vatable"])
    if s["method"] == "Cash":
        opts = sorted({D(math.ceil(total / x) * x) for x in (1, 20, 50, 100, 500, 1000)})
        s["paid"] = money(rng2.choice(opts[:3]))
    else:
        s["paid"] = total
    s["change"] = money(s["paid"] - total)
    k, u, m, a, _ = audit[s["log"]]
    audit[s["log"]] = (k, u, m, a, f"Sale #{s['id']}, total {total}, {s['method']}")
# keep sale_item_id in sale order
sale_items.sort(key=lambda i: (i["sale"], i["id"]))
for n, i in enumerate(sale_items, 1):
    i["id"] = n

# Voids
for day, reason in [(-21, "Wrong items punched"), (-9, "Customer cancelled purchase"), (-2, "Duplicate transaction")]:
    s = next(x for x in sales if x["day"] == day and len(x["items"]) >= 1)
    s["status"], s["voided_by"], s["void_reason"] = "Voided", ADMIN, reason
    ev(day, s["sec"] + 600, "void", sale=s)
    log(day, s["sec"] + 600, ADMIN, "POS", "Void Sale", f"Sale #{s['id']} voided (Admin PIN): {reason}")

# Customer returns
returns, return_items = [], []


def add_return(day, sec, sale_day, unit_pids, restock, reason, by=CASHIER):
    # most recent eligible sale on or up to 5 days before sale_day
    for s in sorted(sales, key=lambda x: (-x["day"], x["sec"])):
        if not (sale_day - 5 <= s["day"] <= sale_day) or s["status"] != "Completed":
            continue
        for it in s["items"]:
            if it["pid"] in unit_pids and it["ret"] == 0:
                rq = qty(1)
                rid = len(returns) + 1
                refund = money(it["lt"] / it["q"] * rq)
                ri = dict(id=len(return_items) + 1, ret=rid, item=it, pid=it["pid"], q=rq, restock=restock)
                returns.append(dict(id=rid, sale=s["id"], by=by, reason=reason, refund=refund, day=day, sec=sec))
                return_items.append(ri)
                it["ret"] = rq
                if restock:
                    ev(day, sec, "return", ri=ri, user=by)
                else:
                    add_damage(day, sec + 30, it["pid"], rq, "CustomerReturn", reason, by, ref=ri["id"])
                log(day, sec, by, "POS", "Process Return", f"Return #{rid} on sale #{s['id']}, refund {refund}")
                return
    raise SystemExit(f"no sale on day {sale_day} with products {unit_pids}")


add_return(-10, hm(15), -11, {10, 11, 16, 17, 14, 20}, True, "Wrong size bought")
add_return(-6, hm(11), -7, {16, 17, 14}, False, "Defective on installation")
add_return(0, hm(5), -2, {10, 11, 12, 16, 17, 19, 20}, True, "Extra item, not used")

# Logins
for day in range(-(SALES_DAYS - 1), 1):
    log(day, hm(7, 20) if day else hm(0, 5), CASHIER, "System", "Login", "cashier1 signed in")
    log(day, hm(7, 40) if day else hm(0, 8), ADMIN, "System", "Login", "admin signed in")

# ---------------------------------------------------------------------------
# Replay: work out opening balances, then build the ledger.
# ---------------------------------------------------------------------------
events.sort(key=lambda e: e["key"])


def stock_delta(e):
    """[(pid, qty_change, movement_type, ref_type, ref_id, remarks, user)]"""
    k = e["kind"]
    if k == "receive":
        return [(e["pid"], e["q"], "RECEIVE", "GoodsReceipt", e["gr"], None, e["user"])]
    if k == "sale":
        s = e["sale"]
        return [(i["pid"], -i["q"], "SALE", "Sale", s["id"], None, s["cashier"]) for i in s["items"]]
    if k == "void":
        s = e["sale"]
        return [(i["pid"], i["q"], "VOID", "Sale", s["id"], s["void_reason"], ADMIN) for i in s["items"]]
    if k == "return":
        ri = e["ri"]
        return [(ri["pid"], ri["q"], "RETURN", "SaleReturn", ri["ret"], "Restocked", e["user"])]
    if k == "adjust":
        a = e["adj"]
        t = "ADJUST_IN" if a["q"] > 0 else "ADJUST_OUT"
        return [(a["pid"], a["q"], t, "StockAdjustment", a["id"], a["reason"], ADMIN)]
    if k == "damage" and e["moves_stock"]:
        d = e["dmg"]
        return [(d["pid"], -d["q"], "DAMAGED", "DamagedStock", d["id"], d["reason"], d["by"])]
    return []


# opening = max(target - net change, lowest running dip) so stock never goes negative
net = {p: D("0") for p in PROD}
low = {p: D("0") for p in PROD}
for e in events:
    for pid, q, *_ in stock_delta(e):
        net[pid] += q
        low[pid] = min(low[pid], net[pid])
opening = {}
for p in PROD:
    floor = D(5) if p in LOW_STOCK else PROD[p]["rl"]   # never dip below reorder level unless meant to be low
    opening[p] = qty(max(PROD[p]["target"] - net[p], -low[p] + floor))

stock = {p: D("0") for p in PROD}
damaged = {p: D("0") for p in PROD}
movements = []
for e in events:
    if e["kind"] == "opening":
        p = e["pid"]
        stock[p] = opening[p]
        movements.append((p, "OPENING", opening[p], stock[p], None, None, "Opening balance", ADMIN, e["day"], e["sec"]))
        continue
    if e["kind"] == "snapshot":
        e["item"]["snap"] = stock[e["item"]["pid"]]
        continue
    if e["kind"] == "damage":
        damaged[e["dmg"]["pid"]] += e["dmg"]["q"]
    if e["kind"] in ("supplier_return_damaged", "writeoff"):
        damaged[e["dmg"]["pid"]] -= e["dmg"]["q"]
        e["dmg"]["status"] = "ReturnedToSupplier" if e["kind"] == "supplier_return_damaged" else "WrittenOff"
    for pid, q, mtype, rtype, rid, remarks, user in stock_delta(e):
        stock[pid] += q
        assert stock[pid] >= 0, (pid, e)
        movements.append((pid, mtype, q, stock[pid], rtype, rid, remarks, user, e["day"], e["sec"]))

for p in PROD:
    pr = PROD[p]
    if p in LOW_STOCK:
        assert 0 < stock[p] < pr["rl"], (p, stock[p], pr["rl"])
    else:
        assert stock[p] > pr["rl"], (p, stock[p], pr["rl"])
    assert damaged[p] >= 0
# latest received cost becomes the product's cost price
for gi in gr_items:
    PROD[gi["pid"]]["cost"] = gi["uc"]

# ---------------------------------------------------------------------------
# Write SQL
# ---------------------------------------------------------------------------
out = []
w = out.append


def insert(table, cols, rows, chunk=200):
    if not rows:
        return
    for i in range(0, len(rows), chunk):
        w(f"INSERT INTO {table} ({', '.join(cols)}) VALUES")
        w(",\n".join("  (" + ", ".join(str(v) for v in r) + ")" for r in rows[i:i + chunk]) + ";")
    w("")


def b(v):
    return "1" if v else "0"


w("""-- =============================================================================
--  Chua Hardware Shop - seed data
--  GENERATED by database/tools/generate_seed.py - edit the generator, not this file.
--
--  Run AFTER 01_schema.sql. All dates are relative to the moment you import,
--  so the dashboards always show the last 30 days of activity.
--
--  Logins (BCrypt cost 11):
--    admin        / admin123   (Admin)               <-- CHANGE THIS PASSWORD AFTER FIRST LOGIN
--    cashier1     / pass123    (Cashier)
--    clerk1       / pass123    (InventoryClerk)
--    procurement1 / pass123    (ProcurementOfficer)
--  Admin PIN (approves sale voids): admin = 1234   <-- CHANGE THIS PIN TOO
--
--  Integrity guaranteed by the generator:
--    products.stock_qty   = SUM(stock_movements.qty_change) per product
--    stock_movements.balance_after = running balance (OPENING row first)
--    products.damaged_qty = damaged units still on hand (status 'Reported')
-- =============================================================================

USE chua_hardware_shop;
SET NAMES utf8mb4;
SET time_zone = '+08:00';

START TRANSACTION;
""")

w("-- ---------------------------------------------------------------- users")
w("-- !! Change the admin password after the first login !!")
insert("users", ["user_id", "username", "password_hash", "full_name", "role", "admin_pin_hash", "is_active",
                 "last_login", "created_at"], [
    (1, "'admin'", sq(HASH_ADMIN), "'Shop Administrator'", "'Admin'", sq(HASH_PIN), 1, ts(0, hm(0, 8)), ts(OPENING_DAY - 1, hm(8))),
    (2, "'cashier1'", sq(HASH_PASS), "'Maria Santos'", "'Cashier'", "NULL", 1, ts(0, hm(0, 5)), ts(OPENING_DAY - 1, hm(9))),
    (3, "'clerk1'", sq(HASH_PASS), "'Jose Ramirez'", "'InventoryClerk'", "NULL", 1, ts(-1, hm(16)), ts(OPENING_DAY - 1, hm(9, 2))),
    (4, "'procurement1'", sq(HASH_PASS), "'Ana Villanueva'", "'ProcurementOfficer'", "NULL", 1, ts(-1, hm(14)), ts(OPENING_DAY - 1, hm(9, 4))),
])

w("-- ---------------------------------------------------------------- settings")
insert("settings", ["setting_key", "setting_value"], [
    ("'store_name'", "'E.G. Chua Hardware'"),
    ("'store_address'", "'9 Rizal Street, Centro 15, Aparri, Cagayan'"),
    ("'tin'", "'000-000-000-00000'"),
    ("'vat_registered'", "'1'"),
    ("'vat_rate'", "'12'"),
    ("'receipt_footer'", sq("Thank you for shopping! Please keep this receipt for returns within 7 days.")),
    ("'allow_negative_stock'", "'0'"),
    ("'default_reorder_level'", "'10'"),
    ("'receipt_paper_mm'", "'80'"),
    ("'mysql_bin_path'", sq("C:\\xampp\\mysql\\bin")),
    ("'backup_folder'", "''"),
])

w("-- ---------------------------------------------------------------- number_series")
w("-- last_number continues after the seeded documents. Format: {prefix}{year}-{0000}; INV-{yyyyMMdd}-{0000}")
insert("number_series", ["series_key", "prefix", "last_number", "`year`"], [
    ("'INV'", "'INV-'", len(sales), "YEAR(CURDATE())"),
    ("'PR'", "'PR-'", len(prs), "YEAR(CURDATE())"),
    ("'PO'", "'PO-'", len(pos), "YEAR(CURDATE())"),
    ("'GR'", "'GR-'", len(grs), "YEAR(CURDATE())"),
    ("'RET'", "'RET-'", len(returns), "YEAR(CURDATE())"),
    ("'SRET'", "'SRET-'", len(sup_returns), "YEAR(CURDATE())"),
])

w("-- ---------------------------------------------------------------- categories")
insert("categories", ["category_id", "name", "is_active"], [(i + 1, sq(c), 1) for i, c in enumerate(CATEGORIES)])

w("-- ---------------------------------------------------------------- suppliers")
insert("suppliers", ["supplier_id", "name", "contact_person", "phone", "email", "address", "terms", "is_active"],
       [(i + 1, *(sq(x) for x in s), 1) for i, s in enumerate(SUPPLIERS)])

w("-- ---------------------------------------------------------------- products")
w("-- Variation families: #5 Deformed Bar (10/12/16 mm), #9 Common Wire Nails (4/2/3 in), #10 PVC Pipe (1/2, 3/4, 1 in),")
w("--   #22 Blue PVC Elbow 90° (1/2, 3/4 in), #35 Polyethylene Water Tank (500/1000 L), #37 Coco Lumber (2x2/2x3/2x4).")
w("-- Below reorder level: #1 Portland Cement, #13 Teflon Tape, #18 Latex Paint.")
insert("products", ["product_id", "sku", "barcode", "name", "parent_product_id", "variant_label", "category_id",
                    "unit", "cost_price", "selling_price", "stock_qty", "damaged_qty", "reorder_level",
                    "reorder_qty", "preferred_supplier_id", "is_active", "created_at", "updated_at"],
       [(p["id"], sq(p["sku"]), sq(p["barcode"]), sq(p["name"]), p["parent"] or "NULL", sq(p["variant"]),
         p["cat"], sq(p["unit"]), p["cost"], p["sell"], stock[p["id"]], qty(damaged[p["id"]]), p["rl"], p["rq"],
         p["sup"], 1, ts(OPENING_DAY, hm(7)), ts(OPENING_DAY, hm(7))) for p in PROD.values()])

w("-- ---------------------------------------------------------------- product_images")
w("-- Photos from the products/ folder (JPEG), one per product. Credits for the Wikimedia Commons photos: products/README.md.")
_cache = {}
for pid in sorted(PHOTO_MAP):
    key = PHOTO_MAP[pid]
    if key not in _cache:
        _cache[key] = photo_jpeg(*key)
    w(f"INSERT INTO product_images (product_id, image, updated_at) VALUES ({pid}, 0x{_cache[key].hex()}, {ts(OPENING_DAY, hm(7))});")
w("")

w("-- ---------------------------------------------------------------- purchase_requests")
insert("purchase_requests", ["pr_id", "pr_no", "requested_by", "source", "status", "remarks", "approved_by",
                             "approved_at", "created_at"],
       [(r["id"], docno("PR-", r["id"]), r["by"], sq(r["source"]), sq(r["status"]), sq(r["remarks"]),
         r["approved_by"] or "NULL", ts(*r["appr"]) if r["appr"] else "NULL", ts(r["day"], r["sec"])) for r in prs])
insert("purchase_request_items", ["pr_item_id", "pr_id", "product_id", "qty_requested", "current_stock_snapshot"],
       [(i["id"], i["pr"], i["pid"], i["q"], i["snap"]) for i in pr_items])

w("-- ---------------------------------------------------------------- purchase_orders")
insert("purchase_orders", ["po_id", "po_no", "pr_id", "supplier_id", "status", "order_date", "expected_date",
                           "total_amount", "created_by", "approved_by"],
       [(o["id"], docno("PO-", o["id"]), o["pr"] or "NULL", o["sup"], sq(o["status"]), ts(o["day"], o["sec"]),
         ts(o["expected"], hm(9)) if o["expected"] != 0 else "TIMESTAMP(CURDATE(), '09:00:00')",
         o["total"], o["created_by"], o["approved_by"] or "NULL") for o in pos])
insert("purchase_order_items", ["po_item_id", "po_id", "product_id", "qty_ordered", "qty_received", "unit_cost",
                                "line_total"],
       [(i["id"], i["po"], i["pid"], i["q"], i["rec"], i["uc"], i["lt"]) for i in po_items])

w("-- ---------------------------------------------------------------- goods_receipts")
insert("goods_receipts", ["gr_id", "gr_no", "po_id", "supplier_dr_no", "received_by", "received_at", "remarks"],
       [(g["id"], docno("GR-", g["id"]), g["po"], sq(g["dr"]), g["by"], ts(g["day"], g["sec"]), sq(g["remarks"]))
        for g in grs])
insert("goods_receipt_items", ["gr_item_id", "gr_id", "po_item_id", "product_id", "qty_received", "qty_damaged",
                               "unit_cost"],
       [(i["id"], i["gr"], i["poi"], i["pid"], i["good"], i["dmg"], i["uc"]) for i in gr_items])

w("-- ---------------------------------------------------------------- sales")
insert("sales", ["sale_id", "invoice_no", "cashier_id", "sale_date", "subtotal", "discount_total", "vatable_sales",
                 "vat_amount", "total", "amount_paid", "change_due", "payment_method", "payment_ref",
                 "customer_name", "status", "voided_by", "void_reason"],
       [(s["id"], invno(s["id"], ts(s["day"], s["sec"])), s["cashier"], ts(s["day"], s["sec"]), s["subtotal"], s["disc"],
         s["vatable"], s["vat"], s["total"], s["paid"], s["change"], sq(s["method"]), sq(s["ref"]), sq(s["cust"]),
         sq(s["status"]), s["voided_by"] or "NULL", sq(s["void_reason"])) for s in sales])
insert("sale_items", ["sale_item_id", "sale_id", "product_id", "qty", "unit_price", "discount", "line_total",
                      "qty_returned"],
       [(i["id"], i["sale"], i["pid"], i["q"], i["price"], i["disc"], i["lt"], i["ret"]) for i in sale_items])

w("-- ---------------------------------------------------------------- sale_returns")
insert("sale_returns", ["return_id", "return_no", "sale_id", "processed_by", "reason", "refund_amount", "created_at"],
       [(r["id"], docno("RET-", r["id"]), r["sale"], r["by"], sq(r["reason"]), r["refund"], ts(r["day"], r["sec"]))
        for r in returns])
insert("sale_return_items", ["return_item_id", "return_id", "sale_item_id", "product_id", "qty", "restock"],
       [(i["id"], i["ret"], i["item"]["id"], i["pid"], i["q"], b(i["restock"])) for i in return_items])

w("-- ---------------------------------------------------------------- damaged_stock / supplier_returns")
insert("damaged_stock", ["damage_id", "product_id", "qty", "source", "reason", "status", "reference_id",
                         "reported_by", "created_at"],
       [(d["id"], d["pid"], d["q"], sq(d["source"]), sq(d["reason"]), sq(d["status"]), d["ref"] or "NULL",
         d["by"], ts(d["day"], d["sec"])) for d in damages])
insert("supplier_returns", ["sret_id", "sret_no", "supplier_id", "damage_id", "product_id", "qty", "reason",
                            "created_by", "created_at"],
       [(r["id"], docno("SRET-", r["id"]), r["sup"], r["dmg"]["id"], r["pid"], r["q"], sq(r["reason"]), r["by"],
         ts(r["day"], r["sec"])) for r in sup_returns])

w("-- ---------------------------------------------------------------- stock_adjustments")
insert("stock_adjustments", ["adjustment_id", "product_id", "qty_change", "reason", "status", "requested_by",
                             "approved_by", "created_at"],
       [(a["id"], a["pid"], a["q"], sq(a["reason"]), sq(a["status"]), a["by"], a["appr"] or "NULL",
         ts(a["day"], a["sec"])) for a in adjustments])

w("-- ---------------------------------------------------------------- stock_movements (ledger)")
insert("stock_movements", ["movement_id", "product_id", "movement_type", "qty_change", "balance_after",
                           "reference_type", "reference_id", "remarks", "user_id", "created_at"],
       [(i + 1, m[0], sq(m[1]), m[2], m[3], sq(m[4]), m[5] or "NULL", sq(m[6]), m[7], ts(m[8], m[9]))
        for i, m in enumerate(movements)])

w("-- ---------------------------------------------------------------- audit_logs")
audit.sort(key=lambda a: a[0])
insert("audit_logs", ["log_id", "user_id", "module", "action", "details", "created_at"],
       [(i + 1, a[1] or "NULL", sq(a[2]), sq(a[3]), sq(a[4]), ts(a[0][0], a[0][1])) for i, a in enumerate(audit)])

w("COMMIT;")
w("")
w("-- End of seed data.")

with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(out))

print(f"wrote {os.path.normpath(OUT)}")
print(f"sales={len(sales)} items={len(sale_items)} movements={len(movements)} audit={len(audit)} "
      f"PR={len(prs)} PO={len(pos)} GR={len(grs)} returns={len(returns)}")
for p in PROD.values():
    print(f"  #{p['id']:>2} {p['sku']:<11} open={opening[p['id']]:>9} final={stock[p['id']]:>9} "
          f"rl={p['rl']:>8} dmg={damaged[p['id']]}")
