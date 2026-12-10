Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>
''' ★ The ONLY code that changes products.stock_qty and products.damaged_qty (Plan.md section 5).
'''
''' <see cref="Apply"/> follows the stock rule step by step:
''' <list type="number">
''' <item>Locks the product row (SELECT … FOR UPDATE).</item>
''' <item>Validates the change: the sign must match the movement type, and stock may not go below
''' zero unless Admin turned on allow_negative_stock in Settings.</item>
''' <item>Updates products.stock_qty.</item>
''' <item>Inserts a stock_movements row with balance_after, reference type/id and the signed-in user.</item>
''' <item>Runs inside the caller's transaction: it never commits, so a failed sale, receipt or approval
''' rolls the stock back together with everything else.</item>
''' </list>
''' POS (sales, voids, returns), Procurement (receiving) and Inventory (opening stock, adjustments,
''' damaged stock) all call this class. No other code may UPDATE stock_qty.
''' </summary>
Public NotInheritable Class StockService

    Private Const MaxRemarksLength As Integer = 255

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Changes the stock of <paramref name="productId"/> by <paramref name="qtyChange"/> and writes the ledger row.
    ''' </summary>
    ''' <param name="conn">Open connection of the caller's transaction.</param>
    ''' <param name="tx">The caller's transaction (required: stock never changes outside one).</param>
    ''' <param name="qtyChange">Signed: positive for OPENING, VOID, RETURN, RECEIVE, ADJUST_IN; negative for SALE, ADJUST_OUT, DAMAGED, SUPPLIER_RETURN.</param>
    ''' <param name="referenceType">Source document table: "Sale", "SaleReturn", "GoodsReceipt", "StockAdjustment", "DamagedStock", "SupplierReturn"; Nothing for OPENING.</param>
    ''' <param name="referenceId">Id of the source document, or Nothing.</param>
    ''' <returns>The product's stock after the change (balance_after).</returns>
    ''' <exception cref="InsufficientStockException">Stock would go below zero and negative stock is not allowed.</exception>
    ''' <exception cref="BusinessRuleException">Unknown product, zero quantity, or a sign that does not match the type.</exception>
    Public Shared Function Apply(conn As MySqlConnection, tx As MySqlTransaction, productId As Integer, qtyChange As Decimal,
                                 movementType As StockMovementType, referenceType As String, referenceId As Integer?,
                                 remarks As String) As Decimal
        RequireTransaction(conn, tx)
        Dim userId = Session.UserId     ' throws when nobody is signed in: every movement has a user

        ' 2a. The sign must match the movement type, and zero changes nothing.
        If qtyChange = 0D Then Throw New BusinessRuleException("The quantity must not be zero.")
        If IsInboundMovement(movementType) AndAlso qtyChange < 0D Then
            Throw New BusinessRuleException("A " & MovementTypeName(movementType) & " movement must add stock (positive quantity).")
        End If
        If Not IsInboundMovement(movementType) AndAlso qtyChange > 0D Then
            Throw New BusinessRuleException("A " & MovementTypeName(movementType) & " movement must take stock out (negative quantity).")
        End If

        ' 1. Lock the product row until the caller's transaction ends.
        Dim locked = StockRepository.LockProduct(conn, tx, productId)
        If locked Is Nothing Then Throw New BusinessRuleException("Product #" & productId & " does not exist.")

        ' 2b. No negative stock unless Admin allows it.
        Dim newBalance = locked.StockQty + qtyChange
        If newBalance < 0D AndAlso Not AppSettings.AllowNegativeStock Then
            Throw New InsufficientStockException(productId, locked.Name, locked.StockQty, -qtyChange)
        End If

        ' 3. Update the product.
        StockRepository.UpdateStockQty(conn, tx, productId, newBalance)

        ' 4. Write the ledger row.
        StockRepository.InsertMovement(conn, tx, productId, MovementDbValue(movementType), qtyChange, newBalance,
                                       NullIfBlank(referenceType), referenceId, Clip(remarks), userId)
        Return newBalance
    End Function

    ''' <summary>
    ''' Changes products.damaged_qty (damaged units still on hand) under the same row lock.
    ''' +qty when damage is reported, -qty when it is written off or returned to the supplier.
    ''' There is no ledger row: damaged units are not sellable stock. The damaged_stock row is the record.
    ''' </summary>
    ''' <returns>damaged_qty after the change.</returns>
    ''' <exception cref="InsufficientStockException">damaged_qty would go below zero.</exception>
    Public Shared Function ApplyDamaged(conn As MySqlConnection, tx As MySqlTransaction, productId As Integer,
                                        qtyChange As Decimal) As Decimal
        RequireTransaction(conn, tx)
        If qtyChange = 0D Then Throw New BusinessRuleException("The quantity must not be zero.")

        Dim locked = StockRepository.LockProduct(conn, tx, productId)
        If locked Is Nothing Then Throw New BusinessRuleException("Product #" & productId & " does not exist.")

        Dim newDamaged = locked.DamagedQty + qtyChange
        If newDamaged < 0D Then
            ' Damaged stock is physical: it can never be negative, whatever the settings say.
            Throw New InsufficientStockException("Only " & UiHelpers.FormatQty(locked.DamagedQty) & " " & locked.Unit &
                                                 " of """ & locked.Name & """ are recorded as damaged; cannot remove " &
                                                 UiHelpers.FormatQty(-qtyChange) & ".")
        End If
        StockRepository.UpdateDamagedQty(conn, tx, productId, newDamaged)
        Return newDamaged
    End Function

    Private Shared Sub RequireTransaction(conn As MySqlConnection, tx As MySqlTransaction)
        If conn Is Nothing Then Throw New ArgumentNullException(NameOf(conn))
        If tx Is Nothing Then
            Throw New ArgumentNullException(NameOf(tx), "Stock changes must run inside the caller's transaction (Db.RunInTransaction).")
        End If
        If tx.Connection IsNot conn Then Throw New ArgumentException("The transaction does not belong to this connection.", NameOf(tx))
    End Sub

    Private Shared Function Clip(remarks As String) As String
        Dim r = NullIfBlank(remarks)
        If r IsNot Nothing AndAlso r.Length > MaxRemarksLength Then r = r.Substring(0, MaxRemarksLength)
        Return r
    End Function

End Class
