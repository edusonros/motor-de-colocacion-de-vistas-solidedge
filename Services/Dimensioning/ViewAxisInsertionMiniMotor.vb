Option Strict Off

Imports System.Globalization
Imports SolidEdgeDraft

''' <summary>
''' Inserts view-owned center marks/centerlines after DrawingViews are generated.
''' Keep this separate from dimensioning: axes belong to the view-generation phase.
''' </summary>
Public NotInheritable Class ViewAxisInsertionMiniMotor
    Private Sub New()
    End Sub

    Public Shared Sub Run(draftDoc As DraftDocument, log As Action(Of String))
        If draftDoc Is Nothing Then Return
        Dim visited As Integer = 0
        Dim ok As Integer = 0
        Dim failed As Integer = 0
        Try
            Dim sheets As Object = CallByName(draftDoc, "Sheets", CallType.Get)
            Dim sheetCount As Integer = CInt(CallByName(sheets, "Count", CallType.Get))
            For s As Integer = 1 To sheetCount
                Dim sheet As Sheet = Nothing
                Try : sheet = TryCast(CallByName(sheets, "Item", CallType.Method, s), Sheet) : Catch : sheet = Nothing : End Try
                If sheet Is Nothing Then Continue For
                Dim views As Object = Nothing
                Try : views = CallByName(sheet, "DrawingViews", CallType.Get) : Catch : views = Nothing : End Try
                If views Is Nothing Then Continue For
                Dim viewCount As Integer = CInt(CallByName(views, "Count", CallType.Get))
                For v As Integer = 1 To viewCount
                    Dim dv As DrawingView = Nothing
                    Try : dv = TryCast(CallByName(views, "Item", CallType.Method, v), DrawingView) : Catch : dv = Nothing : End Try
                    If dv Is Nothing Then Continue For
                    visited += 1
                    If InsertNativeCenterAxes(dv, log) Then
                        ok += 1
                    Else
                        failed += 1
                    End If
                Next
            Next
            Try : CallByName(draftDoc, "UpdateAll", CallType.Method, True) : Catch : End Try
        Catch ex As Exception
            log?.Invoke("[VIEWAXIS][FAIL] message=" & OneLine(ex.Message))
        End Try
        log?.Invoke("[VIEWAXIS][SUMMARY] views=" & visited.ToString(CultureInfo.InvariantCulture) &
                    " ok=" & ok.ToString(CultureInfo.InvariantCulture) &
                    " failed=" & failed.ToString(CultureInfo.InvariantCulture) &
                    " symmetryAxes=planned_next")
    End Sub

    Private Shared Function InsertNativeCenterAxes(dv As DrawingView, log As Action(Of String)) As Boolean
        If dv Is Nothing Then Return False
        Dim viewName As String = ""
        Try : viewName = Convert.ToString(CallByName(dv, "Name", CallType.Get), CultureInfo.InvariantCulture) : Catch : End Try
        Try
            CallByName(dv, "RetrieveCenterLinesCenterMarks", CallType.Method,
                       True, "", False, True, True, True, False, False, True, False, True, True, True, True)
            log?.Invoke("[VIEWAXIS][CENTERMARKS][OK] view=" & viewName)
            Return True
        Catch ex As Exception
            log?.Invoke("[VIEWAXIS][CENTERMARKS][FAIL] view=" & viewName & " message=" & OneLine(ex.Message))
            Return False
        End Try
    End Function

    Private Shared Function OneLine(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return ""
        Return value.Replace(vbCr, " ").Replace(vbLf, " ").Trim()
    End Function
End Class
