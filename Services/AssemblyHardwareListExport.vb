Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text

''' <summary>Exporta tornillería y elementos comerciales del ASM a Excel/CSV.</summary>
Public NotInheritable Class AssemblyHardwareListExport
    Public Const ListFileBaseName As String = "Tornilleria y elementos comerciales"

    Private Sub New()
    End Sub

    Public Shared Function SaveExcelCompatibleList(outDir As String,
                                                   items As IEnumerable(Of AssemblyHardwareItem),
                                                   Optional sourceAsmPath As String = Nothing,
                                                   Optional log As Action(Of String) = Nothing) As String
        If String.IsNullOrWhiteSpace(outDir) Then Return ""
        Directory.CreateDirectory(outDir)

        Dim list = If(items, Enumerable.Empty(Of AssemblyHardwareItem)()).
            OrderBy(Function(h) h.Category, StringComparer.OrdinalIgnoreCase).
            ThenBy(Function(h) h.FileNameNoExt, StringComparer.OrdinalIgnoreCase).
            ToList()

        Dim xlsPath As String = Path.Combine(outDir, ListFileBaseName & ".xls")
        Dim csvPath As String = Path.Combine(outDir, ListFileBaseName & ".csv")

        Try
            File.WriteAllText(xlsPath, BuildHtmlSpreadsheet(list, sourceAsmPath), New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
            log?.Invoke("[LASER][HARDWARE][EXCEL][SAVE] path=" & xlsPath)
        Catch ex As Exception
            log?.Invoke("[LASER][HARDWARE][EXCEL][FAIL] " & ex.Message)
            xlsPath = ""
        End Try

        Try
            File.WriteAllText(csvPath, BuildSemicolonCsv(list, sourceAsmPath), New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
            log?.Invoke("[LASER][HARDWARE][CSV][SAVE] path=" & csvPath)
        Catch ex As Exception
            log?.Invoke("[LASER][HARDWARE][CSV][FAIL] " & ex.Message)
        End Try

        Return If(String.IsNullOrWhiteSpace(xlsPath), csvPath, xlsPath)
    End Function

    Private Shared Function BuildHtmlSpreadsheet(items As List(Of AssemblyHardwareItem), sourceAsmPath As String) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("<html xmlns:o=""urn:schemas-microsoft-com:office:office"" xmlns:x=""urn:schemas-microsoft-com:office:excel"">")
        sb.AppendLine("<head><meta http-equiv=""Content-Type"" content=""text/html; charset=utf-8"">")
        sb.AppendLine("<!--[if gte mso 9]><xml><x:ExcelWorkbook><x:ExcelWorksheets><x:ExcelWorksheet>")
        sb.AppendLine("<x:Name>Tornilleria comercial</x:Name>")
        sb.AppendLine("<x:WorksheetOptions><x:DisplayGridlines/></x:WorksheetOptions>")
        sb.AppendLine("</x:ExcelWorksheet></x:ExcelWorksheets></x:ExcelWorkbook></xml><![endif]-->")
        sb.AppendLine("<style>td,th{border:1px solid #333;padding:4px 8px;font-family:Calibri,Arial;font-size:11pt;}")
        sb.AppendLine("th{background:#7030A0;color:#fff;font-weight:bold;}.torn{background:#FFF2CC;}.tuerca{background:#DDEBF7;}")
        sb.AppendLine(".arand{background:#E2EFDA;}.com{background:#FCE4D6;}</style>")
        sb.AppendLine("</head><body>")
        sb.AppendLine("<h2>Tornillería y elementos comerciales</h2>")
        sb.AppendLine("<p><b>Fecha:</b> " & HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)) & "</p>")
        If Not String.IsNullOrWhiteSpace(sourceAsmPath) Then
            sb.AppendLine("<p><b>Ensamblaje:</b> " & HtmlEncode(sourceAsmPath) & "</p>")
        End If

        Dim totalQty As Integer = items.Sum(Function(h) Math.Max(1, h.Quantity))
        sb.AppendLine("<p><b>Referencias distintas:</b> " & items.Count.ToString(CultureInfo.InvariantCulture) &
                      " | <b>Cantidad total:</b> " & totalQty.ToString(CultureInfo.InvariantCulture) & "</p>")

        sb.AppendLine("<h3>Resumen por categoría</h3><table cellspacing=""0"" cellpadding=""0"">")
        sb.AppendLine("<tr><th>Categoría</th><th>Referencias</th><th>Cantidad</th></tr>")
        For Each grp In items.GroupBy(Function(h) If(h.Category, ""), StringComparer.OrdinalIgnoreCase).OrderBy(Function(g) g.Key)
            sb.AppendLine("<tr><td>" & HtmlEncode(grp.Key) & "</td><td>" &
                          grp.Count().ToString(CultureInfo.InvariantCulture) & "</td><td>" &
                          grp.Sum(Function(h) Math.Max(1, h.Quantity)).ToString(CultureInfo.InvariantCulture) & "</td></tr>")
        Next
        sb.AppendLine("</table>")

        sb.AppendLine("<h3>Detalle</h3><table cellspacing=""0"" cellpadding=""0"">")
        sb.AppendLine("<tr>")
        For Each hdr In GetColumnHeaders()
            sb.AppendLine("<th>" & HtmlEncode(hdr) & "</th>")
        Next
        sb.AppendLine("</tr>")

        Dim n As Integer = 0
        For Each h In items
            n += 1
            Dim rowClass As String = "com"
            Select Case If(h.Category, "").ToLowerInvariant()
                Case "tornillo" : rowClass = "torn"
                Case "tuerca" : rowClass = "tuerca"
                Case "arandela" : rowClass = "arand"
            End Select
            sb.AppendLine("<tr class=""" & rowClass & """>")
            For Each cell In GetRowCells(n, h)
                sb.AppendLine("<td>" & HtmlEncode(cell) & "</td>")
            Next
            sb.AppendLine("</tr>")
        Next
        sb.AppendLine("</table></body></html>")
        Return sb.ToString()
    End Function

    Private Shared Function BuildSemicolonCsv(items As List(Of AssemblyHardwareItem), sourceAsmPath As String) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("# Tornilleria y elementos comerciales")
        sb.AppendLine("# Fecha;" & DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
        If Not String.IsNullOrWhiteSpace(sourceAsmPath) Then sb.AppendLine("# ASM;" & CsvCell(sourceAsmPath))
        sb.AppendLine(String.Join(";"c, GetColumnHeaders().Select(Function(hdr) CsvCell(hdr))))
        Dim n As Integer = 0
        For Each h In items
            n += 1
            sb.AppendLine(String.Join(";"c, GetRowCells(n, h).Select(Function(c) CsvCell(c))))
        Next
        Return sb.ToString()
    End Function

    Private Shared Function GetColumnHeaders() As String()
        Return New String() {
            "Nº",
            "Categoría",
            "Tipo / especificación",
            "Cantidad",
            "Nombre fichero",
            "Tipo fichero",
            "Observaciones",
            "Ruta fichero"
        }
    End Function

    Private Shared Function GetRowCells(index As Integer, h As AssemblyHardwareItem) As String()
        Return New String() {
            index.ToString(CultureInfo.InvariantCulture),
            If(h.Category, ""),
            If(String.IsNullOrWhiteSpace(h.SizeSpec), h.FileNameNoExt, h.SizeSpec),
            Math.Max(1, h.Quantity).ToString(CultureInfo.InvariantCulture),
            If(h.FileName, ""),
            If(h.Kind, ""),
            If(h.Notes, ""),
            If(h.FilePath, "")
        }
    End Function

    Private Shared Function HtmlEncode(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("""", "&quot;")
    End Function

    Private Shared Function CsvCell(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim t As String = text.Replace("""", """""")
        If t.Contains(";"c) OrElse t.Contains(ControlChars.Cr) OrElse t.Contains(ControlChars.Lf) Then
            Return """" & t & """"
        End If
        Return t
    End Function
End Class
