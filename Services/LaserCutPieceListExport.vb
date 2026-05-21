Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text

''' <summary>Exporta el listado de piezas del plano de corte láser a tabla compatible con Excel.</summary>
Public NotInheritable Class LaserCutPieceListExport
    Public Const ListFileBaseName As String = "Piezas a pedir de Corte"

    Private Sub New()
    End Sub

  ''' <summary>Genera <c>Piezas a pedir de Corte.xls</c> (HTML) y <c>.csv</c> (UTF-8 con ;).</summary>
    Public Shared Function SaveExcelCompatibleList(outDir As String,
                                                   pieces As IEnumerable(Of LaserCutPieceInfo),
                                                   Optional sourceAsmPath As String = Nothing,
                                                   Optional log As Action(Of String) = Nothing) As String
        If String.IsNullOrWhiteSpace(outDir) Then Return ""
        Directory.CreateDirectory(outDir)

        Dim list = If(pieces, Enumerable.Empty(Of LaserCutPieceInfo)()).
            Where(Function(p) p IsNot Nothing AndAlso p.Include).
            OrderBy(Function(p) p.ThicknessMm.GetValueOrDefault(0)).
            ThenBy(Function(p) p.FileNameNoExt, StringComparer.OrdinalIgnoreCase).
            ToList()

        Dim xlsPath As String = Path.Combine(outDir, ListFileBaseName & ".xls")
        Dim csvPath As String = Path.Combine(outDir, ListFileBaseName & ".csv")

        Try
            File.WriteAllText(xlsPath, BuildHtmlSpreadsheet(list, sourceAsmPath), New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
            log?.Invoke("[LASER][EXCEL][SAVE] path=" & xlsPath)
        Catch ex As Exception
            log?.Invoke("[LASER][EXCEL][FAIL] " & ex.Message)
            xlsPath = ""
        End Try

        Try
            File.WriteAllText(csvPath, BuildSemicolonCsv(list, sourceAsmPath), New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
            log?.Invoke("[LASER][CSV][SAVE] path=" & csvPath)
        Catch ex As Exception
            log?.Invoke("[LASER][CSV][FAIL] " & ex.Message)
        End Try

        Return If(String.IsNullOrWhiteSpace(xlsPath), csvPath, xlsPath)
    End Function

    Private Shared Function BuildHtmlSpreadsheet(pieces As List(Of LaserCutPieceInfo), sourceAsmPath As String) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("<html xmlns:o=""urn:schemas-microsoft-com:office:office"" xmlns:x=""urn:schemas-microsoft-com:office:excel"">")
        sb.AppendLine("<head><meta http-equiv=""Content-Type"" content=""text/html; charset=utf-8"">")
        sb.AppendLine("<!--[if gte mso 9]><xml><x:ExcelWorkbook><x:ExcelWorksheets><x:ExcelWorksheet>")
        sb.AppendLine("<x:Name>Piezas corte laser</x:Name>")
        sb.AppendLine("<x:WorksheetOptions><x:DisplayGridlines/></x:WorksheetOptions>")
        sb.AppendLine("</x:ExcelWorksheet></x:ExcelWorksheets></x:ExcelWorkbook></xml><![endif]-->")
        sb.AppendLine("<style>td,th{border:1px solid #333;padding:4px 8px;font-family:Calibri,Arial;font-size:11pt;}")
        sb.AppendLine("th{background:#2F5496;color:#fff;font-weight:bold;}.ok{background:#E2EFDA;}.err{background:#FCE4D6;}</style>")
        sb.AppendLine("</head><body>")
        sb.AppendLine("<h2>Listado piezas — plano corte láser</h2>")
        sb.AppendLine("<p><b>Fecha:</b> " & HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)) & "</p>")
        If Not String.IsNullOrWhiteSpace(sourceAsmPath) Then
            sb.AppendLine("<p><b>Ensamblaje:</b> " & HtmlEncode(sourceAsmPath) & "</p>")
        End If
        Dim totalQty As Integer = pieces.Sum(Function(p) Math.Max(1, p.Quantity))
        Dim placed As Integer = pieces.Where(Function(p) String.Equals(p.Status, "Colocada", StringComparison.OrdinalIgnoreCase)).Count()
        sb.AppendLine("<p><b>Piezas en listado:</b> " & pieces.Count.ToString(CultureInfo.InvariantCulture) &
                      " | <b>Colocadas en plano:</b> " & placed.ToString(CultureInfo.InvariantCulture) &
                      " | <b>Cantidad total:</b> " & totalQty.ToString(CultureInfo.InvariantCulture) & "</p>")
        sb.AppendLine("<table cellspacing=""0"" cellpadding=""0"">")
        sb.AppendLine("<tr>")
        For Each hdr In GetColumnHeaders()
            sb.AppendLine("<th>" & HtmlEncode(hdr) & "</th>")
        Next
        sb.AppendLine("</tr>")

        Dim n As Integer = 0
        For Each p In pieces
            n += 1
            Dim rowClass As String = If(String.Equals(p.Status, "Colocada", StringComparison.OrdinalIgnoreCase), "ok", "err")
            sb.AppendLine("<tr class=""" & rowClass & """>")
            For Each cell In GetRowCells(n, p)
                sb.AppendLine("<td>" & HtmlEncode(cell) & "</td>")
            Next
            sb.AppendLine("</tr>")
        Next
        sb.AppendLine("</table></body></html>")
        Return sb.ToString()
    End Function

    Private Shared Function BuildSemicolonCsv(pieces As List(Of LaserCutPieceInfo), sourceAsmPath As String) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("# Listado piezas plano corte laser")
        sb.AppendLine("# Fecha;" & DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
        If Not String.IsNullOrWhiteSpace(sourceAsmPath) Then sb.AppendLine("# ASM;" & CsvCell(sourceAsmPath))
        sb.AppendLine(String.Join(";"c, GetColumnHeaders().Select(Function(h) CsvCell(h))))
        Dim n As Integer = 0
        For Each p In pieces
            n += 1
            sb.AppendLine(String.Join(";"c, GetRowCells(n, p).Select(Function(c) CsvCell(c))))
        Next
        Return sb.ToString()
    End Function

    Private Shared Function GetColumnHeaders() As String()
        Return New String() {
            "Nº",
            "Nombre pieza",
            "Tipo",
            "Espesor (mm)",
            "Material",
            "Cantidad",
            "Tiene flat",
            "Va plegada",
            "Vista en plano",
            "Estado",
            "Observaciones",
            "Ruta fichero",
            "DFT individual"
        }
    End Function

    Private Shared Function GetRowCells(index As Integer, p As LaserCutPieceInfo) As String()
        Dim thick As String = ""
        If p.ThicknessMm.HasValue AndAlso p.ThicknessMm.Value > 0 Then
            thick = p.ThicknessMm.Value.ToString("0.###", CultureInfo.InvariantCulture)
        ElseIf Not String.IsNullOrWhiteSpace(p.ThicknessText) Then
            thick = p.ThicknessText.Trim()
        End If
        Return New String() {
            index.ToString(CultureInfo.InvariantCulture),
            If(p.FileNameNoExt, ""),
            If(p.FileType, ""),
            thick,
            If(p.Material, ""),
            Math.Max(1, p.Quantity).ToString(CultureInfo.InvariantCulture),
            FormatNullableBool(p.HasFlatPattern),
            FormatNullableBool(p.IsBent),
            If(String.IsNullOrWhiteSpace(p.PlacedViewMode), "—", p.PlacedViewMode),
            If(p.Status, ""),
            If(p.Notes, ""),
            If(p.FilePath, ""),
            If(p.SourceDftPath, "")
        }
    End Function

    Private Shared Function FormatNullableBool(value As Boolean?) As String
        If Not value.HasValue Then Return "?"
        Return If(value.Value, "Sí", "No")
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
