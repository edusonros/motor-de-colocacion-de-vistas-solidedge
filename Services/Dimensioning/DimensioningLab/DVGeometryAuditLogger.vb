Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text

Namespace DimensioningLab

    Public Class DVGeometryAuditLogger
        Private ReadOnly _lines As New List(Of String)()
        Private ReadOnly _errors As New List(Of DVComErrorInfo)()
        Private ReadOnly _sync As New Object()
        Private ReadOnly _uiLog As Action(Of String)

        Public Sub New(Optional uiLog As Action(Of String) = Nothing)
            _uiLog = uiLog
        End Sub

        Public ReadOnly Property ComErrors As List(Of DVComErrorInfo)
            Get
                Return _errors
            End Get
        End Property

        Public Sub Log(message As String)
            Dim line As String = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) & " " & If(message, "")
            SyncLock _sync
                _lines.Add(line)
            End SyncLock
            Try
                If _uiLog IsNot Nothing Then _uiLog.Invoke(message)
            Catch
            End Try
        End Sub

        Public Sub LogCom(context As String, objectName As String, memberName As String, ex As Exception)
            If ex Is Nothing Then Return
            Dim hr As String = ""
            Dim cex = TryCast(ex, COMException)
            If cex IsNot Nothing Then hr = "0x" & cex.ErrorCode.ToString("X8", CultureInfo.InvariantCulture)
            Dim err As New DVComErrorInfo With {
                .Context = If(context, ""),
                .ObjectName = If(objectName, ""),
                .MemberName = If(memberName, ""),
                .HResultHex = hr,
                .Message = If(ex.Message, ""),
                .StackTrace = If(ex.StackTrace, "")
            }
            SyncLock _sync
                _errors.Add(err)
            End SyncLock
            Log("[DVGEOM][COM][ERROR] context=" & OneLine(err.Context) &
                " object=" & OneLine(err.ObjectName) &
                " member=" & OneLine(err.MemberName) &
                If(String.IsNullOrWhiteSpace(hr), "", " HRESULT=" & hr) &
                " message=" & OneLine(err.Message))
        End Sub

        Public Function WriteArtifacts(snapshot As DVGeometrySnapshot, logFolder As String) As DVGeometrySnapshot
            If snapshot Is Nothing Then Return Nothing
            If String.IsNullOrWhiteSpace(logFolder) Then logFolder = DiagnosticsLogPaths.GetRepositoryDocsLogsDirectory()
            Directory.CreateDirectory(logFolder)

            Dim stamp As String = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
            snapshot.LogFolder = logFolder
            snapshot.SummaryLogPath = Path.Combine(logFolder, "dv_geometry_summary_" & stamp & ".txt")
            snapshot.EntitiesCsvPath = Path.Combine(logFolder, "dv_geometry_entities_" & stamp & ".csv")
            snapshot.PointsCsvPath = Path.Combine(logFolder, "dv_geometry_points_" & stamp & ".csv")
            snapshot.ComErrorsPath = Path.Combine(logFolder, "dv_geometry_com_errors_" & stamp & ".txt")
            snapshot.RawJsonPath = Path.Combine(logFolder, "dv_geometry_raw_" & stamp & ".json")

            File.WriteAllText(snapshot.SummaryLogPath, BuildSummaryText(snapshot), Encoding.UTF8)
            File.WriteAllText(snapshot.EntitiesCsvPath, BuildEntitiesCsv(snapshot), Encoding.UTF8)
            File.WriteAllText(snapshot.PointsCsvPath, BuildPointsCsv(snapshot), Encoding.UTF8)
            File.WriteAllText(snapshot.ComErrorsPath, BuildComErrorsText(), Encoding.UTF8)
            File.WriteAllText(snapshot.RawJsonPath, BuildRawJson(snapshot), Encoding.UTF8)
            Return snapshot
        End Function

        Private Function BuildSummaryText(snapshot As DVGeometrySnapshot) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("[DVGEOM][SUMMARY][DOC]")
            sb.AppendLine("DftPath=" & snapshot.DftPath)
            sb.AppendLine("CapturedAt=" & snapshot.CapturedAt.ToString("o", CultureInfo.InvariantCulture))
            Dim s = snapshot.Summary
            sb.AppendLine("Sheets=" & s.SheetCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DrawingViews=" & s.DrawingViewCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("ModelMembers=" & s.ModelMemberCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVLines2d=" & s.DVLines2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVArcs2d=" & s.DVArcs2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVCircles2d=" & s.DVCircles2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVEllipses2d=" & s.DVEllipses2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVEllipticalArcs2d=" & s.DVEllipticalArcs2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVLineStrings2d=" & s.DVLineStrings2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVPoints2d=" & s.DVPoints2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DVBSplineCurves2d=" & s.DVBSplineCurves2dCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("GraphicMembers=" & s.GraphicMemberCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("ComErrors=" & s.ComErrorCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine()
            sb.AppendLine("=== Execution log ===")
            SyncLock _sync
                For Each line In _lines
                    sb.AppendLine(line)
                Next
            End SyncLock
            Return sb.ToString()
        End Function

        Private Function BuildEntitiesCsv(snapshot As DVGeometrySnapshot) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("EntityUid,Sheet,DrawingView,ModelMember,EntityKind,EntityIndex,OrientationClass,Length,Radius,Diameter,ReferenceExists,ReferenceKeyExists,KeyPointCount,ReferencePointCount,ErrorCount,Key,EdgeType,RawRangeMinX,RawRangeMinY,RawRangeMaxX,RawRangeMaxY,SheetRangeMinX,SheetRangeMinY,SheetRangeMaxX,SheetRangeMaxY")
            For Each e In snapshot.AllEntities()
                sb.AppendLine(String.Join(",", {
                    Csv(e.EntityUid), Csv(e.SheetName), Csv(e.ViewName), Csv(e.ModelMemberName), Csv(e.EntityKind),
                    e.EntityIndex.ToString(CultureInfo.InvariantCulture), Csv(e.OrientationClass),
                    Csv(GetRaw(e, "Length")), Csv(GetRaw(e, "Radius")), Csv(GetRaw(e, "Diameter")),
                    Csv(e.ReferenceExists.ToString(CultureInfo.InvariantCulture)),
                    Csv(e.ReferenceKeyExists.ToString(CultureInfo.InvariantCulture)),
                    Csv(If(e.KeyPointCount.HasValue, e.KeyPointCount.Value.ToString(CultureInfo.InvariantCulture), "")),
                    Csv(If(e.ReferencePoints Is Nothing, "0", e.ReferencePoints.Count.ToString(CultureInfo.InvariantCulture))),
                    e.ErrorCount.ToString(CultureInfo.InvariantCulture), Csv(e.Key), Csv(e.EdgeType),
                    CsvD(e.RawRangeMinX), CsvD(e.RawRangeMinY), CsvD(e.RawRangeMaxX), CsvD(e.RawRangeMaxY),
                    CsvD(e.SheetRangeMinX), CsvD(e.SheetRangeMinY), CsvD(e.SheetRangeMaxX), CsvD(e.SheetRangeMaxY)
                }))
            Next
            Return sb.ToString()
        End Function

        Private Function BuildPointsCsv(snapshot As DVGeometrySnapshot) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("EntityUid,Sheet,DrawingView,ModelMember,EntityKind,PointKind,Index,XView,YView,XSheet,YSheet,SourceMethod,Success,ErrorMessage")
            For Each e In snapshot.AllEntities()
                If e.ReferencePoints Is Nothing Then Continue For
                For Each p In e.ReferencePoints
                    sb.AppendLine(String.Join(",", {
                        Csv(e.EntityUid), Csv(e.SheetName), Csv(e.ViewName), Csv(e.ModelMemberName), Csv(e.EntityKind),
                        Csv(p.PointKind), p.Index.ToString(CultureInfo.InvariantCulture),
                        CsvD(p.XView), CsvD(p.YView), CsvD(p.XSheet), CsvD(p.YSheet),
                        Csv(p.SourceMethod), Csv(p.Success.ToString(CultureInfo.InvariantCulture)), Csv(p.ErrorMessage)
                    }))
                Next
            Next
            Return sb.ToString()
        End Function

        Private Function BuildComErrorsText() As String
            Dim sb As New StringBuilder()
            SyncLock _sync
                For Each item In _errors
                    sb.AppendLine("[COM][ERROR]")
                    sb.AppendLine("context=" & item.Context)
                    sb.AppendLine("object=" & item.ObjectName)
                    sb.AppendLine("member=" & item.MemberName)
                    sb.AppendLine("hresult=" & item.HResultHex)
                    sb.AppendLine("message=" & item.Message)
                    sb.AppendLine("stackTrace=")
                    sb.AppendLine(item.StackTrace)
                    sb.AppendLine("---")
                Next
            End SyncLock
            Return sb.ToString()
        End Function

        Private Function BuildRawJson(snapshot As DVGeometrySnapshot) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("{")
            sb.AppendLine("  ""dftPath"": " & Json(snapshot.DftPath) & ",")
            sb.AppendLine("  ""capturedAt"": " & Json(snapshot.CapturedAt.ToString("o", CultureInfo.InvariantCulture)) & ",")
            sb.AppendLine("  ""summary"": {")
            Dim s = snapshot.Summary
            sb.AppendLine("    ""sheets"": " & s.SheetCount.ToString(CultureInfo.InvariantCulture) & ",")
            sb.AppendLine("    ""drawingViews"": " & s.DrawingViewCount.ToString(CultureInfo.InvariantCulture) & ",")
            sb.AppendLine("    ""modelMembers"": " & s.ModelMemberCount.ToString(CultureInfo.InvariantCulture) & ",")
            sb.AppendLine("    ""entities"": " & snapshot.AllEntities().Count.ToString(CultureInfo.InvariantCulture) & ",")
            sb.AppendLine("    ""comErrors"": " & s.ComErrorCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("  },")
            sb.AppendLine("  ""entities"": [")
            Dim all = snapshot.AllEntities()
            For i As Integer = 0 To all.Count - 1
                Dim e = all(i)
                sb.Append("    {""uid"": ").Append(Json(e.EntityUid)).
                    Append(", ""sheet"": ").Append(Json(e.SheetName)).
                    Append(", ""view"": ").Append(Json(e.ViewName)).
                    Append(", ""modelMember"": ").Append(Json(e.ModelMemberName)).
                    Append(", ""kind"": ").Append(Json(e.EntityKind)).
                    Append(", ""index"": ").Append(e.EntityIndex.ToString(CultureInfo.InvariantCulture)).
                    Append(", ""points"": ").Append(If(e.ReferencePoints Is Nothing, 0, e.ReferencePoints.Count).ToString(CultureInfo.InvariantCulture)).
                    Append(", ""referenceExists"": ").Append(If(e.ReferenceExists, "true", "false")).
                    Append("}")
                If i < all.Count - 1 Then sb.Append(",")
                sb.AppendLine()
            Next
            sb.AppendLine("  ]")
            sb.AppendLine("}")
            Return sb.ToString()
        End Function

        Private Shared Function GetRaw(e As DVEntityInfo, key As String) As String
            If e Is Nothing OrElse e.RawProperties Is Nothing Then Return ""
            If e.RawProperties.ContainsKey(key) Then Return e.RawProperties(key)
            Return ""
        End Function

        Private Shared Function CsvD(v As Double?) As String
            If Not v.HasValue Then Return """"""
            Return Csv(v.Value.ToString("R", CultureInfo.InvariantCulture))
        End Function

        Private Shared Function Csv(v As String) As String
            Return """" & If(v, "").Replace("""", """""") & """"
        End Function

        Private Shared Function Json(v As String) As String
            Return """" & If(v, "").Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "\r").Replace(vbLf, "\n") & """"
        End Function

        Private Shared Function OneLine(v As String) As String
            Return If(v, "").Replace(vbCr, " ").Replace(vbLf, " ")
        End Function
    End Class

End Namespace
