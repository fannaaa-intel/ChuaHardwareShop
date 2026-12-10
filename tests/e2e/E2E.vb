Option Strict On
Option Explicit On
Imports System.Globalization
Imports ChuaHardwareShop

' Plan.md section 11 end-to-end scenario, run against the real services on the throwaway chua_hardware_shop_e2e database.
Module E2E
    Private _fails As Integer
    Private _n As Integer
    Private ReadOnly Auth As New AuthService()

    Private Sub Check(id As String, what As String, expected As Object, actual As Object)
        _n += 1
        Dim e = Convert.ToString(expected, CultureInfo.InvariantCulture)
        Dim a = Convert.ToString(actual, CultureInfo.InvariantCulture)
        Dim ok = String.Equals(e, a, StringComparison.Ordinal)
        If Not ok Then _fails += 1
        Console.WriteLine(id & " | " & what & " | " & e & " | " & a & " | " & If(ok, "PASS", "FAIL"))
    End Sub

    Private Function Q(sql As String, ParamArray ps As MySqlConnector.MySqlParameter()) As String
        Dim v = Db.ExecuteScalar(sql, ps)
        If v Is Nothing OrElse TypeOf v Is DBNull Then Return "NULL"
        If TypeOf v Is Decimal Then Return DirectCast(v, Decimal).ToString("0.###", CultureInfo.InvariantCulture)
        Return Convert.ToString(v, CultureInfo.InvariantCulture)
    End Function

    Private Function Throws(Of T As Exception)(a As Action) As String
        Try
            a()
            Return "no error"
        Catch ex As T
            Return GetType(T).Name
        Catch ex As Exception
            Return ex.GetType().Name & ": " & ex.Message
        End Try
    End Function

    Private Sub SignIn(user As String, pass As String)
        If Session.IsLoggedIn Then Auth.Logout()
        Dim r = Auth.Login(user, pass)
        If Not r.Success Then Throw New Exception("Login failed for " & user & ": " & r.Message)
    End Sub

    Function Main() As Integer
        Dim stamp = DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture)
        Dim startLog = CLng(Q("SELECT COALESCE(MAX(log_id),0) FROM audit_logs;"))
        Dim pid As Integer
        Try
            ' 1. Admin creates the three users and sets the Admin PIN.
            SignIn("admin", "admin123")
            Dim admin As New AdminService()
            admin.SaveUser(0, "e2e_cash" & stamp, "Eve Cashier", UserRole.Cashier, True, "pass1234")
            admin.SaveUser(0, "e2e_clerk" & stamp, "Ike Clerk", UserRole.InventoryClerk, True, "pass1234")
            admin.SaveUser(0, "e2e_proc" & stamp, "Pia Officer", UserRole.ProcurementOfficer, True, "pass1234")
            Check("E2E-01", "3 users created with roles", "Cashier,InventoryClerk,ProcurementOfficer",
                  Q("SELECT GROUP_CONCAT(role ORDER BY role) FROM users WHERE username LIKE @p;", Db.P("@p", "e2e_%" & stamp)))
            admin.SetAdminPin(Session.UserId, "2468", "2468")
            Check("E2E-01b", "Admin PIN set", "1", Q("SELECT admin_pin_hash IS NOT NULL FROM users WHERE username='admin';"))

            ' 2. Clerk adds Cement 40kg (stock 10, reorder level 20, reorder qty 50).
            SignIn("e2e_clerk" & stamp, "pass1234")
            Dim inv As New InventoryService()
            Dim catId = CInt(Q("SELECT MIN(category_id) FROM categories WHERE is_active = 1;"))
            Dim supId = CInt(Q("SELECT MIN(supplier_id) FROM suppliers WHERE is_active = 1;"))
            pid = inv.SaveProduct(New Product With {.Name = "Cement 40kg E2E" & stamp, .Sku = "E2E-CEM-" & stamp, .CategoryId = catId, .Unit = "bag",
                                                    .CostPrice = 230D, .SellingPrice = 265D, .ReorderLevel = 20D, .ReorderQty = 50D,
                                                    .PreferredSupplierId = supId}, 10D)
            Dim stock = Function() Q("SELECT stock_qty FROM products WHERE product_id=@id;", Db.P("@id", pid))
            Dim damaged = Function() Q("SELECT damaged_qty FROM products WHERE product_id=@id;", Db.P("@id", pid))
            Check("E2E-02", "Product added, stock", "10", stock())
            Check("E2E-02b", "Ledger OPENING +10, balance 10", "OPENING 10 10",
                  Q("SELECT CONCAT(movement_type,' ',TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM qty_change)),' ',TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM balance_after))) FROM stock_movements WHERE product_id=@id ORDER BY movement_id LIMIT 1;", Db.P("@id", pid)))

            ' 3. Low stock → Create PR → Pending.
            Dim low = inv.GetLowStock("E2E" & stamp, Nothing, Nothing)
            Check("E2E-03", "Cement in Low stock list", "1", low.Count)
            Dim pr = inv.CreateLowStockPurchaseRequest({pid})
            Check("E2E-03b", "PR status / source / qty", "Pending LowStock 50",
                  Q("SELECT CONCAT(r.status,' ',r.source,' ',TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM i.qty_requested))) FROM purchase_requests r JOIN purchase_request_items i ON i.pr_id=r.pr_id WHERE r.pr_id=@id;", Db.P("@id", pr.PrId)))
            Check("E2E-03c", "Clerk cannot approve (role check)", "UnauthorizedAccessException",
                  Throws(Of UnauthorizedAccessException)(Sub() Call New AdminService().Approve(ApprovalKind.PurchaseRequest, pr.PrId, Nothing)))

            ' 4. Admin approves the PR in the approvals inbox.
            SignIn("admin", "admin123")
            admin = New AdminService()
            Check("E2E-04a", "PR listed in Approvals inbox", "True",
                  admin.GetPendingApprovals(ApprovalKind.PurchaseRequest).Any(Function(a) a.Id = pr.PrId).ToString())
            admin.Approve(ApprovalKind.PurchaseRequest, pr.PrId, "E2E ok")
            Check("E2E-04", "PR status after approval", "Approved", Q("SELECT status FROM purchase_requests WHERE pr_id=@id;", Db.P("@id", pr.PrId)))

            ' 5. Procurement converts → PO for approval → Admin approves → printed.
            SignIn("e2e_proc" & stamp, "pass1234")
            Dim proc As New ProcurementService()
            Dim conv = proc.ConvertToPurchaseOrders(pr.PrId, Nothing, DateTime.Today.AddDays(3), True)
            Dim poId = conv.Orders(0).PoId
            Check("E2E-05a", "PR Converted, PO ForApproval", "Converted ForApproval",
                  Q("SELECT CONCAT(r.status,' ',o.status) FROM purchase_requests r JOIN purchase_orders o ON o.pr_id=r.pr_id WHERE o.po_id=@id;", Db.P("@id", poId)))
            SignIn("admin", "admin123")
            Call New AdminService().Approve(ApprovalKind.PurchaseOrder, poId, Nothing)
            SignIn("e2e_proc" & stamp, "pass1234")
            proc = New ProcurementService()
            Dim po = proc.GetPurchaseOrder(poId)
            Check("E2E-05b", "PO Approved, can print", "Approved True", po.Status & " " & po.CanPrint.ToString())
            proc.LogPrint(po)
            Check("E2E-05c", "Print PO audited", "1", Q("SELECT COUNT(*) FROM audit_logs WHERE action='Print PO' AND details LIKE @p AND log_id>@s;", Db.P("@p", po.PoNo & "%"), Db.P("@s", startLog)))

            ' 6. Receive 48 good + 2 damaged.
            Dim item = po.Items(0)
            Check("E2E-06x", "Over-receiving refused (51 of 50)", "BusinessRuleException",
                  Throws(Of BusinessRuleException)(Sub() proc.ReceiveGoods(poId, "DR-X", Nothing, Nothing,
                      {New ReceiveLineRequest With {.PoItemId = item.PoItemId, .QtyGood = 51D, .UnitCost = 230D}})))
            Dim gr = proc.ReceiveGoods(poId, "DR-" & stamp, Nothing, "Torn bags",
                                       {New ReceiveLineRequest With {.PoItemId = item.PoItemId, .QtyGood = 48D, .QtyDamaged = 2D, .UnitCost = 232D}})
            Check("E2E-06", "Stock after receiving", "58", stock())
            Check("E2E-06b", "damaged_qty after receiving", "2", damaged())
            Check("E2E-06c", "PO status", "PartiallyReceived", Q("SELECT status FROM purchase_orders WHERE po_id=@id;", Db.P("@id", poId)))
            Check("E2E-06d", "Latest cost updated", "232", Q("SELECT cost_price FROM products WHERE product_id=@id;", Db.P("@id", pid)))

            ' 7. Damaged 2 → supplier return.
            Dim dmg = proc.GetReturnableDamage().First(Function(d) d.ProductId = pid)
            Dim sret = proc.ReturnDamageToSupplier(dmg.DamageId, dmg.SuggestedSupplierId.Value, "Torn on arrival")
            Check("E2E-07", "Damage status", "ReturnedToSupplier", Q("SELECT status FROM damaged_stock WHERE damage_id=@id;", Db.P("@id", dmg.DamageId)))
            Check("E2E-07b", "damaged_qty after return / sellable stock unchanged", "0 58", damaged() & " " & stock())

            ' 8. Cashier sells 5 cement.
            SignIn("e2e_cash" & stamp, "pass1234")
            Dim sales As New SalesService()
            Dim line = Function(q As Decimal) New CartLine With {.ProductId = pid, .Name = "Cement", .Unit = "bag", .UnitPrice = 265D, .Qty = q, .StockOnHand = 58D}
            Check("E2E-08x", "Sale beyond stock refused", "InsufficientStockException",
                  Throws(Of InsufficientStockException)(Sub() sales.CompleteSale({line(500D)}, New PaymentInfo With {.Method = PaymentMethod.Cash, .AmountPaid = 200000D})))
            Check("E2E-08y", "Refused sale left stock untouched", "58", stock())
            Dim sale1 = sales.CompleteSale({line(5D)}, New PaymentInfo With {.Method = PaymentMethod.Cash, .AmountPaid = 1500D})
            Check("E2E-08", "Stock after sale", "53", stock())
            Check("E2E-08b", "Ledger SALE -5 balance 53", "SALE -5 53",
                  Q("SELECT CONCAT(movement_type,' ',TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM qty_change)),' ',TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM balance_after))) FROM stock_movements WHERE product_id=@id ORDER BY movement_id DESC LIMIT 1;", Db.P("@id", pid)))
            Check("E2E-08c", "Sale saved with invoice + 1 item, change 175", "1 175", sale1.Items.Count & " " & sale1.ChangeDue.ToString("0.##", CultureInfo.InvariantCulture))

            ' 9. Customer returns 1 (restock).
            Dim ret = sales.ProcessReturn(sale1.SaleId, {New ReturnLineRequest With {.SaleItemId = sale1.Items(0).SaleItemId, .Qty = 1D, .Restock = True}}, "Extra bag")
            Check("E2E-09", "Stock after return", "54", stock())
            Check("E2E-09b", "Refund = 1 x 265", "265", ret.RefundAmount.ToString("0.##", CultureInfo.InvariantCulture))

            ' 10. Another sale, voided with the Admin PIN → stock restored.
            Dim sale2 = sales.CompleteSale({line(3D)}, New PaymentInfo With {.Method = PaymentMethod.GCash, .Reference = "GC" & stamp})
            Check("E2E-10a", "Stock after 2nd sale", "51", stock())
            Check("E2E-10x", "Wrong PIN refused", "BusinessRuleException",
                  Throws(Of BusinessRuleException)(Sub() sales.VoidSale(sale2.SaleId, "0000", "test")))
            sales.VoidSale(sale2.SaleId, "2468", "Customer cancelled")
            Check("E2E-10", "Stock after void", "54", stock())
            Check("E2E-10b", "Sale status / voided_by", "Voided admin",
                  Q("SELECT CONCAT(s.status,' ',u.username) FROM sales s JOIN users u ON u.user_id=s.voided_by WHERE s.sale_id=@id;", Db.P("@id", sale2.SaleId)))

            ' 11. Dashboard, reports, approvals review and audit agree.
            SignIn("admin", "admin123")
            Dim dash = New DashboardService().GetAdminDashboardAsync(DashboardRange.Today).GetAwaiter().GetResult()
            Dim dbSales = Q("SELECT COALESCE(SUM(total),0) FROM sales WHERE status='Completed' AND sale_date >= CURDATE();")
            Dim dbTx = Q("SELECT COUNT(*) FROM sales WHERE status='Completed' AND sale_date >= CURDATE();")
            Check("E2E-11a", "Dashboard Sales today = DB completed sales", dbSales, dash.Sales.Value.ToString("0.###", CultureInfo.InvariantCulture))
            Check("E2E-11b", "Dashboard Transactions = DB count", dbTx, dash.Transactions.Value.ToString("0", CultureInfo.InvariantCulture))
            Dim rs As New ReportService()
            Dim sumDef = ReportCatalog.Find(ReportCatalog.SalesSummary)
            Dim rep = rs.Run(sumDef, New ReportFilter With {.FromDate = DateTime.Today, .ToDate = DateTime.Today})
            Dim gross = rep.Data.AsEnumerable().Sum(Function(r) Convert.ToDecimal(r("gross_sales"), CultureInfo.InvariantCulture) - Convert.ToDecimal(r("discounts"), CultureInfo.InvariantCulture))
            Check("E2E-11c", "Sales summary report (gross − discounts) = dashboard", dash.Sales.Value.ToString("0.###", CultureInfo.InvariantCulture), gross.ToString("0.###", CultureInfo.InvariantCulture))
            Dim vr = rs.Run(ReportCatalog.Find(ReportCatalog.VoidsReturns), New ReportFilter With {.FromDate = DateTime.Today, .ToDate = DateTime.Today})
            Dim vrText = String.Join(" ", vr.Data.AsEnumerable().Select(Function(r) String.Join("|", r.ItemArray.Select(Function(o) Convert.ToString(o, CultureInfo.InvariantCulture)))))
            Check("E2E-11d", "Voids/returns report has the void and the return", "True True", vrText.Contains(sale2.InvoiceNo).ToString() & " " & vrText.Contains(ret.ReturnNo).ToString())
            Check("E2E-11e", "Approvals > Sale voids lists the void", "True",
                  New AdminService().GetPendingApprovals(ApprovalKind.SaleVoid).Any(Function(a) a.Id = sale2.SaleId).ToString())
            Check("E2E-11f", "Ledger: net of all movements = stock", stock(),
                  Q("SELECT SUM(qty_change) FROM stock_movements WHERE product_id=@id;", Db.P("@id", pid)))
            Dim expectedActions = {"Add User", "Set Admin PIN", "Add Product", "Opening Stock", "Create PR", "Approve PR", "Create PO", "Convert PR",
                                   "Approve PO", "Print PO", "Receive Goods", "Report Damage", "Supplier Return", "Complete Sale", "Process Return",
                                   "Admin PIN Failed", "Void Sale", "Login", "Logout"}
            Dim missing = expectedActions.Where(Function(a) Q("SELECT COUNT(*) FROM audit_logs WHERE action=@a AND log_id>@s;", Db.P("@a", a), Db.P("@s", startLog)) = "0").ToList()
            Check("E2E-11g", "Audit log has every step", "(none missing)", If(missing.Count = 0, "(none missing)", "missing: " & String.Join(", ", missing)))
            Auth.Logout()

            ' Phase 8 regressions.
            Check("P8-R1", "No UI kit preview pages in the sidebar catalog", "0", PageCatalog.All.Where(Function(p) p.Key.EndsWith(".demo", StringComparison.Ordinal)).Count())
            Dim logFile = IO.Path.Combine(ErrorLog.Folder, "error-" & DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) & ".log")
            ErrorLog.Write("E2E self-test", New InvalidOperationException("E2E test entry " & stamp))
            Check("P8-R2", "ErrorLog writes the daily log file", "True", (IO.File.Exists(logFile) AndAlso IO.File.ReadAllText(logFile).Contains("E2E test entry " & stamp)).ToString())
        Catch ex As Exception
            _fails += 1
            Console.WriteLine("ABORTED: " & ex.ToString())
        End Try
        Console.WriteLine("TOTAL " & _n & " checks, " & _fails & " failed")
        Return If(_fails = 0, 0, 1)
    End Function
End Module
