Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>Reads audit_logs (rows are written only by <see cref="AuditLogger"/>).</summary>
Public Class AuditLogRepository

    Private Const SelectColumns As String =
        "SELECT l.log_id, l.user_id, u.username, u.full_name, l.module, l.action, l.details, l.created_at " &
        "FROM audit_logs l LEFT JOIN users u ON u.user_id = l.user_id "

    Private Const FilterSql As String =
        "WHERE (@from IS NULL OR l.created_at >= @from) AND (@to IS NULL OR l.created_at < @to) " &
        "  AND (@uid IS NULL OR l.user_id = @uid) AND (@sys = 0 OR l.user_id IS NULL) " &
        "  AND (@mod IS NULL OR l.module = @mod) " &
        "  AND (@search IS NULL OR l.action LIKE @like OR l.details LIKE @like OR u.full_name LIKE @like OR u.username LIKE @like) "

    ''' <summary>One page, newest first, plus the number of rows that match the filter.</summary>
    Public Function GetPage(f As AuditLogFilter, offset As Integer, pageSize As Integer) As AuditLogPage
        Dim args = Function() FilterParameters(f)
        Dim total = Convert.ToInt32(Db.ExecuteScalar("SELECT COUNT(*) FROM audit_logs l LEFT JOIN users u ON u.user_id = l.user_id " & FilterSql & ";", args()),
                                    Globalization.CultureInfo.InvariantCulture)
        ' Past the end (rows were filtered away): show the last full page, not just the last row.
        Dim lastPageStart = If(total = 0, 0, ((total - 1) \ pageSize) * pageSize)
        Dim safeOffset = Math.Max(0, Math.Min(offset, lastPageStart))
        Dim p = args().ToList()
        p.Add(Db.P("@skip", safeOffset))
        p.Add(Db.P("@take", pageSize))
        Dim t = Db.ExecuteDataTable(SelectColumns & FilterSql & "ORDER BY l.created_at DESC, l.log_id DESC LIMIT @skip, @take;", p.ToArray())
        Return New AuditLogPage With {
            .Rows = t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList(),
            .Total = total, .Offset = safeOffset, .PageSize = pageSize
        }
    End Function

    ''' <summary>The newest <paramref name="count"/> rows (dashboard "Recent activity").</summary>
    Public Async Function GetRecentAsync(count As Integer) As Task(Of List(Of AuditLogEntry))
        Dim t = Await Db.ExecuteDataTableAsync(SelectColumns & "ORDER BY l.created_at DESC, l.log_id DESC LIMIT @n;",
                                               Db.P("@n", count)).ConfigureAwait(False)
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    Private Shared Function FilterParameters(f As AuditLogFilter) As MySqlParameter()
        Return {
            Db.P("@from", If(f.FromDate.HasValue, CType(f.FromDate.Value.Date, Object), Nothing)),
            Db.P("@to", If(f.ToDate.HasValue, CType(f.ToDate.Value.Date.AddDays(1), Object), Nothing)),
            Db.P("@uid", f.UserId),
            Db.P("@sys", If(f.SystemOnly, 1, 0)),
            Db.P("@mod", NullIfBlank(f.Module)),
            Db.P("@search", NullIfBlank(f.Search)),
            Db.P("@like", LikePattern(f.Search))
        }
    End Function

    Private Shared Function Map(r As DataRow) As AuditLogEntry
        Return New AuditLogEntry With {
            .LogId = r.Lng("log_id"),
            .UserId = r.IntOrNothing("user_id"),
            .Username = r.Str("username"),
            .FullName = r.Str("full_name"),
            .Module = r.Text("module"),
            .Action = r.Text("action"),
            .Details = r.Text("details"),
            .CreatedAt = r.Dt("created_at")
        }
    End Function

End Class
