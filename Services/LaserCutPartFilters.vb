Option Strict Off

Imports System.Globalization
Imports System.Linq
Imports System.Text.RegularExpressions

''' <summary>Filtros de exclusión del corte láser y clasificación de tornillería / elementos comerciales.</summary>
Public NotInheritable Class LaserCutPartFilters
    Public Const CategoryScrew As String = "Tornillo"
    Public Const CategoryNut As String = "Tuerca"
    Public Const CategoryWasher As String = "Arandela"
    Public Const CategoryCommercial As String = "Elemento comercial"

    Public Shared ReadOnly ExcludeKeywords As String() = {
        "skf", "nut", "2026", "2026_02", "screw", "duin", "iso", "bolt", "whaser", "washer",
        "snl", "sleeve", "22210", "22211", "22212", "fnl", "motor", "prensa", "estopada", "tornillo",
        "tuerca", "arandela", "fag", "arand", "remache", "rivet", "pasador", "pin"
    }

    Private Shared ReadOnly ScrewKeywords As String() = {"tornillo", "screw", "bolt", "torn_", "tc_"}
    Private Shared ReadOnly NutKeywords As String() = {"tuerca", "nut", "hexnut", "hex_nut"}
    Private Shared ReadOnly WasherKeywords As String() = {"arandela", "arand", "washer", "whaser", "spring_washer"}
    Private Shared ReadOnly CommercialKeywords As String() = {
        "skf", "fag", "snl", "fnl", "sleeve", "22210", "22211", "22212",
        "motor", "prensa", "estopada", "duin", "2026", "2026_02", "remache", "rivet", "pasador"
    }

    Private Shared ReadOnly MetricSpecRegex As New Regex(
        "M\s*(\d+(?:[.,]\d+)?)(?:\s*[xX×]\s*(\d+(?:[.,]\d+)?))?",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private Shared ReadOnly IsoSpecRegex As New Regex(
        "ISO\s*[-_]?\s*(\d+)",
        RegexOptions.Compiled Or RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
    Private Shared ReadOnly DinSpecRegex As New Regex(
        "DIN\s*[-_]?\s*(\d+)",
        RegexOptions.Compiled Or RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    Private Sub New()
    End Sub

    Public Shared Function ShouldExcludeFile(filePath As String) As Boolean
        Return ClassifyHardwareCategory(filePath) IsNot Nothing
    End Function

    ''' <summary>Clasifica tornillería o elemento comercial; Nothing si no aplica.</summary>
    Public Shared Function ClassifyHardwareCategory(filePath As String) As String
        If String.IsNullOrWhiteSpace(filePath) Then Return Nothing
        Dim baseName As String = IO.Path.GetFileNameWithoutExtension(filePath).ToLowerInvariant()

        If WasherKeywords.Any(Function(k) baseName.Contains(k)) Then Return CategoryWasher
        If NutKeywords.Any(Function(k) baseName.Contains(k)) Then Return CategoryNut
        If ScrewKeywords.Any(Function(k) baseName.Contains(k)) Then Return CategoryScrew
        If CommercialKeywords.Any(Function(k) baseName.Contains(k)) Then Return CategoryCommercial
        If baseName.Contains("iso") OrElse baseName.Contains("din") Then
            If MetricSpecRegex.IsMatch(baseName) OrElse IsoSpecRegex.IsMatch(baseName) OrElse DinSpecRegex.IsMatch(baseName) Then
                Return CategoryScrew
            End If
            Return CategoryCommercial
        End If
        If ExcludeKeywords.Any(Function(k) baseName.Contains(k)) Then Return CategoryCommercial
        Return Nothing
    End Function

    ''' <summary>Extrae medida/tipo del nombre de fichero (M8, M8x20, ISO4017, etc.).</summary>
    Public Shared Function TryParseSizeSpec(filePath As String) As String
        If String.IsNullOrWhiteSpace(filePath) Then Return ""
        Dim baseName As String = IO.Path.GetFileNameWithoutExtension(filePath)
        If String.IsNullOrWhiteSpace(baseName) Then Return ""

        Dim parts As New List(Of String)()

        Dim m = MetricSpecRegex.Match(baseName)
        If m.Success Then
            Dim dia = m.Groups(1).Value.Replace(","c, "."c)
            If m.Groups(2).Success AndAlso Not String.IsNullOrWhiteSpace(m.Groups(2).Value) Then
                Dim len = m.Groups(2).Value.Replace(","c, "."c)
                parts.Add("M" & dia & "x" & len)
            Else
                parts.Add("M" & dia)
            End If
        End If

        Dim iso = IsoSpecRegex.Match(baseName)
        If iso.Success Then parts.Add("ISO " & iso.Groups(1).Value)

        Dim din = DinSpecRegex.Match(baseName)
        If din.Success Then parts.Add("DIN " & din.Groups(1).Value)

        If parts.Count = 0 Then
            Dim tokens = baseName.Split(New Char() {" "c, "-"c, "."c}, StringSplitOptions.RemoveEmptyEntries)
            For Each tok In tokens
                Dim t = tok.Trim()
                If t.Length < 2 Then Continue For
                If t.StartsWith("M", StringComparison.OrdinalIgnoreCase) AndAlso t.Length <= 12 Then
                    parts.Add(t.ToUpperInvariant())
                    Exit For
                End If
            Next
        End If

        Return String.Join(" | ", parts.Distinct(StringComparer.OrdinalIgnoreCase))
    End Function
End Class
