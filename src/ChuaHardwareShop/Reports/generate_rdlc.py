"""
Generates the RDLC report layouts in this folder (Plan.md section 9, Phase 7).

    python src/ChuaHardwareShop/Reports/generate_rdlc.py

Every report shares one look, so the layouts are generated from the specs below instead of being
edited one by one in the designer:

  * Page header (every page): store name, address and TIN on the left; report title, date range,
    filters and "Printed by ... on ..." on the right; then a 2 pt line in the module accent color
    (the only color on the page, so it prints well on any printer).
  * Body: one clean table. Bold column header (repeats on every page), thin row lines, optional
    group rows (e.g. per category) with subtotals, and a totals row.
  * Page footer: store / report name and "Page X of Y".

The app fills these report parameters (ReportRenderer.vb): StoreName, StoreAddress, StoreTin,
ReportTitle, DateRange, FilterText, PrintedBy, PrintedAt, AccentColor. The data set is always
named "Main"; its fields are the column aliases of the report's query in ReportRepository.vb.

When you change a spec, keep the column list of the same report in ReportCatalog.vb (used for the
CSV export) in step, then run this script and rebuild.
"""
import os
import uuid
from xml.sax.saxutils import escape

OUT_DIR = os.path.dirname(os.path.abspath(__file__))

PORTRAIT = (8.5, 11.0)
LANDSCAPE = (11.0, 8.5)
MARGIN = 0.5

FONT = "Segoe UI"
INK = "#0F172A"
TEXT2 = "#334155"
MUTED = "#64748B"
RULE = "#E2E8F0"
RULE_STRONG = "#94A3B8"
DANGER_TEXT = "#B91C1C"

PESO = "₱"
FORMATS = {
    "text": None,
    "date": "MMM d, yyyy",
    "datetime": "MMM d, yyyy h:mm tt",
    "int": "#,##0",
    "qty": "#,##0.###",
    "peso": PESO + "#,##0.00;-" + PESO + "#,##0.00",
    "pct": "0.0%",
}
TYPES = {
    "text": "System.String", "date": "System.DateTime", "datetime": "System.DateTime",
    "int": "System.Int64", "qty": "System.Decimal", "peso": "System.Decimal", "pct": "System.Decimal",
}
RIGHT = {"int", "qty", "peso", "pct"}


def col(field, caption, width, kind="text", total=None, color=None, bold=False):
    """total: None, "sum" or an RDL expression (starting with =). color: optional RDL color expression."""
    return dict(field=field, caption=caption, width=width, kind=kind, total=total, color=color, bold=bold)


# --------------------------------------------------------------------------------------------
# Report specs (file name -> layout). Widths are inches and add up to the body width:
# 7.5 in portrait, 10 in landscape (Letter, 0.5 in margins).
# --------------------------------------------------------------------------------------------
AVG_SALE = ('=IIf(Sum(Fields!transactions.Value) = 0, CDec(0), Sum(Fields!net_sales.Value) / '
            'IIf(Sum(Fields!transactions.Value) = 0, 1, Sum(Fields!transactions.Value)))')

REPORTS = {
    "SalesSummary": dict(
        page=LANDSCAPE,
        columns=[
            col("period", "Period", 2.0),
            col("transactions", "Transactions", 0.95, "int", "sum"),
            col("gross_sales", "Gross sales", 1.05, "peso", "sum"),
            col("discounts", "Discounts", 0.9, "peso", "sum"),
            col("net_sales", "Net sales", 1.1, "peso", "sum", bold=True),
            col("vatable_sales", "VATable sales", 1.05, "peso", "sum"),
            col("vat_amount", "VAT", 0.95, "peso", "sum"),
            col("exempt_sales", "VAT-exempt / 0%", 1.0, "peso", "sum"),
            col("avg_sale", "Average sale", 1.0, "peso", AVG_SALE),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " period)", " periods)")',
        empty="No completed sales in this period.",
    ),
    "SalesByProduct": dict(
        page=PORTRAIT,
        group=dict(field="category", label="=Fields!category.Value"),
        columns=[
            col("sku", "SKU", 1.0),
            col("product", "Product", 2.6),
            col("unit", "Unit", 0.5),
            col("qty_sold", "Qty sold", 0.75, "qty"),
            col("qty_returned", "Returned", 0.75, "qty"),
            col("amount", "Amount", 1.1, "peso", "sum", bold=True),
            col("share", "% of sales", 0.8, "pct", "sum"),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " product)", " products)")',
        empty="No completed sales in this period.",
    ),
    "VoidsReturns": dict(
        page=LANDSCAPE,
        columns=[
            col("doc_date", "Date", 1.3, "datetime"),
            col("kind", "Type", 0.55, bold=True),
            col("doc_no", "Document", 1.3),
            col("invoice_no", "Invoice", 1.3),
            col("sold_by", "Sold by", 1.0),
            col("processed_by", "Approved / processed by", 1.05),
            col("reason", "Reason", 1.25),
            col("items", "Items", 1.45),
            col("amount", "Amount", 0.8, "peso", "sum", bold=True),
        ],
        total_label=('="Voids: " & Sum(IIf(Fields!kind.Value = "Void", 1, 0)) & " (" & '
                     'Format(Sum(IIf(Fields!kind.Value = "Void", Fields!amount.Value, CDec(0))), "' + FORMATS["peso"] + '") & ")'
                     '    Returns: " & Sum(IIf(Fields!kind.Value = "Return", 1, 0)) & " (" & '
                     'Format(Sum(IIf(Fields!kind.Value = "Return", Fields!amount.Value, CDec(0))), "' + FORMATS["peso"] + '") & ")'
                     '    Total"'),
        empty="No voids or returns in this period.",
    ),
    "InventoryValuation": dict(
        page=PORTRAIT,
        group=dict(field="category", label="=Fields!category.Value"),
        columns=[
            col("sku", "SKU", 0.9),
            col("product", "Product", 2.0),
            col("unit", "Unit", 0.4),
            col("stock_qty", "In stock", 0.65, "qty"),
            col("cost_price", "Unit cost", 0.75, "peso"),
            col("cost_value", "Value at cost", 0.95, "peso", "sum", bold=True),
            col("selling_price", "Price", 0.8, "peso"),
            col("retail_value", "Value at price", 1.05, "peso", "sum"),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " product)", " products)")',
        empty="No active products in this category.",
    ),
    "StockLedger": dict(
        page=LANDSCAPE,
        columns=[
            col("created_at", "Date", 1.25, "datetime"),
            col("sku", "SKU", 0.9),
            col("product", "Product", 1.9),
            col("movement_type", "Type", 0.9),
            col("reference", "Reference", 1.2),
            col("qty_in", "In", 0.65, "qty", "sum"),
            col("qty_out", "Out", 0.65, "qty", "sum"),
            col("balance_after", "Balance", 0.7, "qty", bold=True),
            col("user_name", "User", 1.0),
            col("remarks", "Remarks", 0.85),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " movement)", " movements)")',
        empty="No stock movements match these filters.",
    ),
    "LowStock": dict(
        page=LANDSCAPE,
        columns=[
            col("sku", "SKU", 0.95),
            col("product", "Product", 2.2),
            col("category", "Category", 1.4),
            col("unit", "Unit", 0.45),
            col("stock_qty", "In stock", 0.7, "qty", bold=True),
            col("reorder_level", "Reorder level", 0.8, "qty"),
            col("reorder_qty", "Reorder qty", 0.8, "qty"),
            col("on_order", "On order", 0.75, "qty"),
            col("stock_status", "Status", 0.9, bold=True,
                color='=IIf(Fields!stock_status.Value = "Out of stock", "' + DANGER_TEXT + '", "' + INK + '")'),
            col("preferred_supplier", "Preferred supplier", 1.05),
        ],
        total_label=('=CountRows() & IIf(CountRows() = 1, " item", " items") & " at or below the reorder level, " & '
                     'Sum(IIf(Fields!stock_status.Value = "Out of stock", 1, 0)) & " out of stock"'),
        empty="No product is at or below its reorder level.",
    ),
    "DamagedStock": dict(
        page=LANDSCAPE,
        columns=[
            col("created_at", "Reported", 1.2, "datetime"),
            col("sku", "SKU", 0.85),
            col("product", "Product", 1.85),
            col("qty", "Qty", 0.6, "qty", bold=True),
            col("unit", "Unit", 0.45),
            col("source", "Source", 0.9),
            col("reason", "Reason", 1.2),
            col("status", "Status", 1.1),
            col("reported_by", "Reported by", 0.95),
            col("cost_value", "Value at cost", 0.9, "peso", "sum", bold=True),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " record)", " records)")',
        empty="No damaged stock matches these filters.",
    ),
    "PurchaseOrders": dict(
        page=LANDSCAPE,
        columns=[
            col("po_no", "PO no.", 0.95, bold=True),
            col("order_date", "Ordered", 0.9, "date"),
            col("supplier", "Supplier", 1.7),
            col("status", "Status", 1.0),
            col("expected_date", "Expected", 0.9, "date"),
            col("deliveries", "Deliveries", 0.6, "int", "sum"),
            col("last_received", "Last received", 0.9, "date"),
            col("ordered_amount", "Ordered", 1.0, "peso", "sum"),
            col("received_value", "Received", 1.0, "peso", "sum", bold=True),
            col("open_balance", "Still to receive", 1.05, "peso", "sum"),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " purchase order)", " purchase orders)")',
        empty="No purchase orders match these filters.",
    ),
    "SupplierSummary": dict(
        page=PORTRAIT,
        columns=[
            col("supplier", "Supplier", 2.1, bold=True),
            col("deliveries", "Deliveries", 0.7, "int", "sum"),
            col("purchase_orders", "POs", 0.55, "int", "sum"),
            col("qty_received", "Qty received", 0.8, "qty", "sum"),
            col("qty_damaged", "Qty damaged", 0.7, "qty", "sum"),
            col("damaged_value", "Damaged value", 1.0, "peso", "sum"),
            col("received_value", "Received value", 1.05, "peso", "sum", bold=True),
            col("share", "Share", 0.6, "pct", "sum"),
        ],
        total_label='="Total (" & CountRows() & IIf(CountRows() = 1, " supplier)", " suppliers)")',
        empty="Nothing was received from suppliers in this period.",
    ),
    "AuditTrail": dict(
        page=LANDSCAPE,
        columns=[
            col("created_at", "When", 1.35, "datetime"),
            col("user_name", "User", 1.4),
            col("module", "Module", 0.85),
            col("action", "Action", 1.5, bold=True),
            col("details", "Details", 4.9),
        ],
        total_label='=Format(CountRows(), "#,##0") & IIf(CountRows() = 1, " entry", " entries")',
        empty="No audit entries match these filters.",
    ),
}

PARAMETERS = ["StoreName", "StoreAddress", "StoreTin", "ReportTitle", "DateRange", "FilterText",
              "PrintedBy", "PrintedAt", "AccentColor"]


# --------------------------------------------------------------------------------------------
# RDL building blocks
# --------------------------------------------------------------------------------------------
class Names:
    """Textbox names must be unique in a report."""

    def __init__(self):
        self.n = 0

    def next(self, prefix):
        self.n += 1
        return "%s%d" % (prefix, self.n)


def x(value):
    return escape(value, {'"': "&quot;"}) if value is not None else ""


def inch(v):
    return ("%.4f" % v).rstrip("0").rstrip(".") + "in"


def border(side, color, width, style="Solid"):
    return "<%s><Color>%s</Color><Style>%s</Style><Width>%s</Width></%s>" % (side, color, style, width, side)


def textbox(name, value, size=8, bold=False, color=INK, align="Left", fmt=None, borders="", pad=(3, 3, 2, 2),
            can_grow=True, valign="Middle", position=""):
    weight = "<FontWeight>Bold</FontWeight>" if bold else ""
    fmt_xml = "<Format>%s</Format>" % x(fmt) if fmt else ""
    return (
        '<Textbox Name="%s">' % name
        + "<CanGrow>%s</CanGrow><KeepTogether>true</KeepTogether>" % ("true" if can_grow else "false")
        + "<Paragraphs><Paragraph><TextRuns><TextRun>"
        + "<Value>%s</Value>" % x(value)
        + "<Style><FontFamily>%s</FontFamily><FontSize>%gpt</FontSize>%s%s<Color>%s</Color></Style>"
        % (FONT, size, weight, fmt_xml, x(color))
        + "</TextRun></TextRuns><Style><TextAlign>%s</TextAlign></Style></Paragraph></Paragraphs>" % align
        + "<rd:DefaultName>%s</rd:DefaultName>" % name
        + position
        + "<Style><Border><Style>None</Style></Border>%s<VerticalAlign>%s</VerticalAlign>" % (borders, valign)
        + "<PaddingLeft>%dpt</PaddingLeft><PaddingRight>%dpt</PaddingRight><PaddingTop>%dpt</PaddingTop><PaddingBottom>%dpt</PaddingBottom>"
        % pad
        + "</Style></Textbox>"
    )


def positioned(top, left, width, height):
    return "<Top>%s</Top><Left>%s</Left><Height>%s</Height><Width>%s</Width>" % (inch(top), inch(left), inch(height), inch(width))


def cell(content, colspan=1):
    span = "<ColSpan>%d</ColSpan>" % colspan if colspan > 1 else ""
    return "<TablixCell><CellContents>%s%s</CellContents></TablixCell>" % (content, span)


def spanned_cells(content, colspan):
    """A cell spanning colspan columns: RDL wants the covered cells as empty TablixCell elements."""
    return cell(content, colspan) + "<TablixCell />" * (colspan - 1)


def total_value(c):
    if c["total"] is None:
        return ""
    if c["total"] == "sum":
        return "=Sum(Fields!%s.Value)" % c["field"]
    return c["total"]


# --------------------------------------------------------------------------------------------
# Report
# --------------------------------------------------------------------------------------------
def build(name, spec):
    names = Names()
    page_w, page_h = spec["page"]
    body_w = page_w - 2 * MARGIN
    cols = spec["columns"]
    width_sum = round(sum(c["width"] for c in cols), 4)
    if abs(width_sum - body_w) > 0.001:
        raise SystemExit("%s: columns add up to %s in, the body is %s in wide" % (name, width_sum, body_w))
    group = spec.get("group")

    # Leading columns without a total are merged into the label cell of the group and totals rows.
    lead = 0
    for c in cols:
        if c["total"] is not None:
            break
        lead += 1
    lead = max(1, lead)

    rows = []
    hierarchy = []

    # Left padding per column: a gutter where a left-aligned column follows a right-aligned one, so the
    # numbers do not run into the text beside them.
    lpad = [10 if i > 0 and c["kind"] not in RIGHT and cols[i - 1]["kind"] in RIGHT else 3
            for i, c in enumerate(cols)]

    # Column header row (repeats on every page).
    header_cells = ""
    for i, c in enumerate(cols):
        header_cells += cell(textbox(names.next("hdr"), c["caption"], size=8, bold=True, color=TEXT2,
                                     align="Right" if c["kind"] in RIGHT else "Left",
                                     borders=border("BottomBorder", INK, "1pt"), pad=(lpad[i], 3, 4, 4)))
    rows.append((0.3, header_cells))
    hierarchy.append("<TablixMember><KeepWithGroup>After</KeepWithGroup><RepeatOnNewPage>true</RepeatOnNewPage></TablixMember>")

    # Group header row with subtotals.
    if group:
        g_cells = spanned_cells(textbox(names.next("grp"), group["label"], size=8.5, bold=True,
                                        borders=border("BottomBorder", RULE_STRONG, "0.75pt"), pad=(3, 3, 8, 3)), lead)
        for i, c in enumerate(cols[lead:], lead):
            g_cells += cell(textbox(names.next("grp"), total_value(c), size=8.5, bold=True,
                                    align="Right" if c["kind"] in RIGHT else "Left", fmt=FORMATS[c["kind"]],
                                    borders=border("BottomBorder", RULE_STRONG, "0.75pt"), pad=(lpad[i], 3, 8, 3)))
        rows.append((0.32, g_cells))

    # Detail row.
    d_cells = ""
    for i, c in enumerate(cols):
        d_cells += cell(textbox(names.next("fld"), "=Fields!%s.Value" % c["field"], size=8, bold=c["bold"],
                                color=c["color"] or INK, align="Right" if c["kind"] in RIGHT else "Left",
                                fmt=FORMATS[c["kind"]], borders=border("BottomBorder", RULE, "0.5pt"), pad=(lpad[i], 3, 2, 2)))
    rows.append((0.24, d_cells))

    if group:
        hierarchy.append(
            "<TablixMember><Group Name=\"grp_%s\"><GroupExpressions><GroupExpression>=Fields!%s.Value</GroupExpression>"
            "</GroupExpressions></Group><TablixMembers>"
            "<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>"
            "<TablixMember><Group Name=\"Details\" /></TablixMember>"
            "</TablixMembers></TablixMember>" % (group["field"], group["field"]))
    else:
        hierarchy.append("<TablixMember><Group Name=\"Details\" /></TablixMember>")

    # Totals row.
    top_rule = border("TopBorder", INK, "1.5pt")
    t_cells = spanned_cells(textbox(names.next("tot"), spec["total_label"], size=8.5, bold=True, borders=top_rule,
                                    pad=(3, 3, 5, 3)), lead)
    for i, c in enumerate(cols[lead:], lead):
        t_cells += cell(textbox(names.next("tot"), total_value(c), size=8.5, bold=True,
                                align="Right" if c["kind"] in RIGHT else "Left", fmt=FORMATS[c["kind"]],
                                borders=top_rule, pad=(lpad[i], 3, 5, 3)))
    rows.append((0.3, t_cells))
    hierarchy.append("<TablixMember><KeepWithGroup>Before</KeepWithGroup></TablixMember>")

    table_h = sum(h for h, _ in rows)
    tablix = (
        '<Tablix Name="ReportTable"><TablixBody><TablixColumns>'
        + "".join("<TablixColumn><Width>%s</Width></TablixColumn>" % inch(c["width"]) for c in cols)
        + "</TablixColumns><TablixRows>"
        + "".join("<TablixRow><Height>%s</Height><TablixCells>%s</TablixCells></TablixRow>" % (inch(h), cells)
                  for h, cells in rows)
        + "</TablixRows></TablixBody>"
        + "<TablixColumnHierarchy><TablixMembers>" + "<TablixMember />" * len(cols) + "</TablixMembers></TablixColumnHierarchy>"
        + "<TablixRowHierarchy><TablixMembers>" + "".join(hierarchy) + "</TablixMembers></TablixRowHierarchy>"
        + "<RepeatColumnHeaders>true</RepeatColumnHeaders>"
        + "<DataSetName>Main</DataSetName>"
        + "<NoRowsMessage>%s</NoRowsMessage>" % x(spec["empty"])
        + positioned(0.05, 0, body_w, table_h)
        + "<Style><Border><Style>None</Style></Border><FontFamily>%s</FontFamily><FontSize>9pt</FontSize><Color>%s</Color></Style>"
        % (FONT, MUTED)
        + "</Tablix>"
    )

    # Page header: store on the left, report on the right, accent line under both.
    left_w = body_w * 0.48
    right_l = body_w * 0.40
    right_w = body_w - right_l
    header_items = "".join([
        textbox(names.next("ph"), "=Parameters!StoreName.Value", size=13, bold=True, can_grow=False, valign="Top",
                pad=(0, 0, 0, 0), position=positioned(0, 0, left_w, 0.28)),
        textbox(names.next("ph"), "=Parameters!StoreAddress.Value", size=8.5, color=MUTED, can_grow=False, valign="Top",
                pad=(0, 0, 0, 0), position=positioned(0.3, 0, left_w, 0.36)),
        textbox(names.next("ph"), '=IIf(Len(Parameters!StoreTin.Value) > 0, "TIN " & Parameters!StoreTin.Value, "")',
                size=8.5, color=MUTED, can_grow=False, valign="Top", pad=(0, 0, 0, 0), position=positioned(0.68, 0, left_w, 0.2)),
        textbox(names.next("ph"), "=Parameters!ReportTitle.Value", size=13, bold=True, align="Right", can_grow=False,
                valign="Top", pad=(0, 0, 0, 0), position=positioned(0, right_l, right_w, 0.28)),
        textbox(names.next("ph"), "=Parameters!DateRange.Value", size=9, bold=True, color=TEXT2, align="Right",
                can_grow=False, valign="Top", pad=(0, 0, 0, 0), position=positioned(0.3, right_l, right_w, 0.2)),
        textbox(names.next("ph"), "=Parameters!FilterText.Value", size=8, color=MUTED, align="Right", can_grow=False,
                valign="Top", pad=(0, 0, 0, 0), position=positioned(0.5, right_l, right_w, 0.2)),
        textbox(names.next("ph"), '="Printed by " & Parameters!PrintedBy.Value & " on " & Parameters!PrintedAt.Value',
                size=8, color=MUTED, align="Right", can_grow=False, valign="Top", pad=(0, 0, 0, 0),
                position=positioned(0.68, right_l, right_w, 0.2)),
        '<Line Name="AccentLine">' + positioned(0.95, 0, body_w, 0)
        + "<Style><Border><Color>=Parameters!AccentColor.Value</Color><Style>Solid</Style><Width>2pt</Width></Border></Style></Line>",
    ])
    page_header = ("<PageHeader><Height>1.05in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>"
                   "<ReportItems>%s</ReportItems><Style><Border><Style>None</Style></Border></Style></PageHeader>" % header_items)

    footer_items = "".join([
        '<Line Name="FooterRule">' + positioned(0.02, 0, body_w, 0)
        + "<Style><Border><Color>%s</Color><Style>Solid</Style><Width>0.5pt</Width></Border></Style></Line>" % RULE_STRONG,
        textbox(names.next("pf"), '=Parameters!StoreName.Value & "  ·  " & Parameters!ReportTitle.Value', size=7.5,
                color=MUTED, can_grow=False, pad=(0, 0, 0, 0), position=positioned(0.07, 0, body_w * 0.7, 0.2)),
        textbox(names.next("pf"), '="Page " & Globals!PageNumber & " of " & Globals!TotalPages', size=7.5, color=MUTED,
                align="Right", can_grow=False, pad=(0, 0, 0, 0), position=positioned(0.07, body_w * 0.7, body_w * 0.3, 0.2)),
    ])
    page_footer = ("<PageFooter><Height>0.3in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>"
                   "<ReportItems>%s</ReportItems><Style><Border><Style>None</Style></Border></Style></PageFooter>" % footer_items)

    fields = []
    seen = set()
    for c in cols:
        if c["field"] not in seen:
            seen.add(c["field"])
            fields.append((c["field"], TYPES[c["kind"]]))
    if group and group["field"] not in seen:
        fields.append((group["field"], "System.String"))

    params = "".join(
        '<ReportParameter Name="%s"><DataType>String</DataType><Nullable>true</Nullable><DefaultValue><Values><Value>=""</Value>'
        "</Values></DefaultValue><AllowBlank>true</AllowBlank><Prompt>%s</Prompt><Hidden>true</Hidden></ReportParameter>" % (p, p)
        for p in PARAMETERS)

    stable = lambda key: str(uuid.uuid5(uuid.NAMESPACE_URL, "chua-hardware-shop/reports/" + name + "/" + key))
    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        "<!-- Generated by generate_rdlc.py. Edit the spec there, not this file. -->\n"
        '<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition" '
        'xmlns:rd="http://schemas.microsoft.com/SQLServer/reporting/reportdesigner">'
        "<AutoRefresh>0</AutoRefresh>"
        "<DataSources><DataSource Name=\"ReportData\"><ConnectionProperties><DataProvider>System.Data.DataSet</DataProvider>"
        "<ConnectString>/* Local Connection */</ConnectString></ConnectionProperties>"
        "<rd:DataSourceID>%s</rd:DataSourceID></DataSource></DataSources>" % stable("datasource")
        + "<DataSets><DataSet Name=\"Main\"><Query><DataSourceName>ReportData</DataSourceName>"
        "<CommandText>/* Local Query */</CommandText></Query><Fields>"
        + "".join("<Field Name=\"%s\"><DataField>%s</DataField><rd:TypeName>%s</rd:TypeName></Field>" % (f, f, t)
                  for f, t in fields)
        + "</Fields></DataSet></DataSets>"
        + "<Body><ReportItems>%s</ReportItems><Height>%s</Height><Style /></Body>" % (tablix, inch(table_h + 0.1))
        + "<ReportParameters>%s</ReportParameters>" % params
        + "<Width>%s</Width>" % inch(body_w)
        + "<Page>%s%s<PageHeight>%s</PageHeight><PageWidth>%s</PageWidth>" % (page_header, page_footer, inch(page_h), inch(page_w))
        + "<LeftMargin>%s</LeftMargin><RightMargin>%s</RightMargin><TopMargin>%s</TopMargin><BottomMargin>%s</BottomMargin>"
        % (inch(MARGIN), inch(MARGIN), inch(0.45), inch(0.4))
        + "<Style /></Page>"
        + "<Language>en-US</Language>"
        + "<ConsumeContainerWhitespace>true</ConsumeContainerWhitespace>"
        + "<rd:ReportUnitType>Inch</rd:ReportUnitType><rd:ReportID>%s</rd:ReportID>" % stable("report")
        + "</Report>\n"
    )


def main():
    for name, spec in REPORTS.items():
        path = os.path.join(OUT_DIR, name + ".rdlc")
        with open(path, "w", encoding="utf-8", newline="\r\n") as f:
            f.write(build(name, spec))
        print("wrote", os.path.relpath(path))


if __name__ == "__main__":
    main()
