Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports SolidEdgeDraft

Namespace DimensioningLab
    Public Class DVGeom2Extractor
        Private Const InitValue As Double = -9999.0R
        Private Const RawTolerance As Double = 0.0000001R
        Private Const SheetTolerance As Double = 0.0000001R
        Private ReadOnly _log As Action(Of String)

        Public Sub New(Optional log As Action(Of String) = Nothing)
            _log = log
        End Sub

        Public Function ExtractDvLinesTypedFromDraft(draftDoc As DraftDocument,
                                                     logsFolder As String,
                                                     Optional verboseLines As Boolean = False) As DVGeom2Snapshot
            Dim snapshot As New DVGeom2Snapshot()
            snapshot.LogsFolder = If(logsFolder, "")
            If String.IsNullOrWhiteSpace(snapshot.LogsFolder) Then snapshot.LogsFolder = DVGeometryAuditController.GetLogsFolder()
            If Not Directory.Exists(snapshot.LogsFolder) Then Directory.CreateDirectory(snapshot.LogsFolder)

            Log("[DVGEOM2][ENTER]")
            If draftDoc Is Nothing Then
                Log("[DVGEOM2][RESULT] FAIL reason=draftDoc is Nothing")
                Log("[DVGEOM2][END]")
                Return snapshot
            End If

            snapshot.DftPath = SafeDraftPath(draftDoc)
            Log("[DVGEOM2][DOC] path=" & snapshot.DftPath)

            Dim sheetCount As Integer = 0
            Try : sheetCount = CInt(draftDoc.Sheets.Count) : Catch ex As Exception
                snapshot.Summary.ComErrorCount += 1
                Log("[DVGEOM2][RESULT] FAIL reason=Cannot read Sheets.Count: " & OneLine(ex.Message))
                Log("[DVGEOM2][END]")
                Return snapshot
            End Try
            snapshot.Summary.SheetCount = sheetCount

            For si As Integer = 1 To sheetCount
                Dim sh As Sheet = Nothing
                Try
                    sh = CType(draftDoc.Sheets.Item(si), Sheet)
                Catch ex As Exception
                    snapshot.Summary.ComErrorCount += 1
                    Log("[DVGEOM2][LINE][ERROR] view=(sheet) idx=" & si.ToString(CultureInfo.InvariantCulture) & " member=Sheets.Item message=" & OneLine(ex.Message))
                    Continue For
                End Try
                If sh Is Nothing Then Continue For

                Dim sheetName As String = SafeName(sh, "Sheet" & si.ToString(CultureInfo.InvariantCulture))
                Log("[DVGEOM2][SHEET][TRY] name=" & sheetName)

                Dim views As DrawingViews = Nothing
                Dim viewCount As Integer = 0
                Try
                    views = sh.DrawingViews
                    If views IsNot Nothing Then viewCount = CInt(views.Count)
                Catch ex As Exception
                    snapshot.Summary.ComErrorCount += 1
                    Log("[DVGEOM2][LINE][ERROR] view=(sheet) idx=" & si.ToString(CultureInfo.InvariantCulture) & " member=DrawingViews message=" & OneLine(ex.Message))
                End Try

                If views Is Nothing OrElse viewCount <= 0 Then Continue For
                Log("[DVGEOM2][SHEET][SELECT] name=" & sheetName & " views=" & viewCount.ToString(CultureInfo.InvariantCulture))

                For vi As Integer = 1 To viewCount
                    ProcessView(snapshot, sheetName, sh, views, vi, verboseLines)
                Next
            Next

            WriteArtifacts(snapshot)
            Dim resultOk As Boolean = (snapshot.Summary.LineCount > 0 AndAlso snapshot.Summary.UsableLineCount > 0)
            Log("[DVGEOM2][SUMMARY][DOC] sheets=" & snapshot.Summary.SheetCount.ToString(CultureInfo.InvariantCulture) &
                " views=" & snapshot.Summary.ViewCount.ToString(CultureInfo.InvariantCulture) &
                " lines=" & snapshot.Summary.LineCount.ToString(CultureInfo.InvariantCulture) &
                " usable=" & snapshot.Summary.UsableLineCount.ToString(CultureInfo.InvariantCulture) &
                " comErrors=" & snapshot.Summary.ComErrorCount.ToString(CultureInfo.InvariantCulture))
            Log("[DVGEOM2][RESULT] " & If(resultOk, "OK", "FAIL") & " reason=" & If(resultOk, "typed DVLine2d extraction completed", "no usable DVLine2d extracted"))
            Log("[DVGEOM2][END]")
            Return snapshot
        End Function

        Public Function ExtractDVCirclesTypedFromView(viewInfo As DVGeom2ViewInfo,
                                                      logsFolder As String) As DVGeom2CircleSnapshot
            Dim snapshot As New DVGeom2CircleSnapshot()
            snapshot.LogsFolder = If(logsFolder, "")
            If String.IsNullOrWhiteSpace(snapshot.LogsFolder) Then snapshot.LogsFolder = DVGeometryAuditController.GetLogsFolder()
            If Not Directory.Exists(snapshot.LogsFolder) Then Directory.CreateDirectory(snapshot.LogsFolder)
            If viewInfo Is Nothing Then Return snapshot

            snapshot.SheetName = viewInfo.SheetName
            snapshot.ViewName = viewInfo.ViewName
            Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
            If dv Is Nothing Then
                snapshot.ErrorCount += 1
                Log("[DVGEOM2][CIRCLE][SUMMARY] view=" & snapshot.ViewName & " total=0 usable=0 errors=1")
                Return snapshot
            End If

            Dim count As Integer = 0
            Try
                If dv.DVCircles2d IsNot Nothing Then count = CInt(dv.DVCircles2d.Count)
            Catch ex As Exception
                snapshot.ErrorCount += 1
                Log("[DVGEOM2][CIRCLE][ERROR] view=" & snapshot.ViewName & " member=DVCircles2d.Count message=" & OneLine(ex.Message))
            End Try
            snapshot.TotalCircles = count

            For i As Integer = 1 To count
                Dim circle = ExtractCircle(dv, snapshot.SheetName, snapshot.ViewName, i)
                snapshot.Circles.Add(circle)
                If circle.Usable Then
                    snapshot.UsableCircles += 1
                Else
                    snapshot.ErrorCount += 1
                End If
            Next

            WriteCircleArtifacts(snapshot)
            Log("[DVGEOM2][CIRCLE][SUMMARY] view=" & snapshot.ViewName &
                " total=" & snapshot.TotalCircles.ToString(CultureInfo.InvariantCulture) &
                " usable=" & snapshot.UsableCircles.ToString(CultureInfo.InvariantCulture) &
                " errors=" & snapshot.ErrorCount.ToString(CultureInfo.InvariantCulture))
            Return snapshot
        End Function

        Private Sub ProcessView(snapshot As DVGeom2Snapshot, sheetName As String, sheetObj As Sheet, views As DrawingViews, viewIndex As Integer, verboseLines As Boolean)
            Dim dv As DrawingView = Nothing
            Try
                dv = CType(views.Item(viewIndex), DrawingView)
            Catch ex As Exception
                snapshot.Summary.ComErrorCount += 1
                Log("[DVGEOM2][LINE][ERROR] view=(DrawingViews) idx=" & viewIndex.ToString(CultureInfo.InvariantCulture) & " member=DrawingViews.Item message=" & OneLine(ex.Message))
                Return
            End Try
            If dv Is Nothing Then Return

            Dim viewName As String = SafeName(dv, "DrawingView" & viewIndex.ToString(CultureInfo.InvariantCulture))
            Log("[DVGEOM2][VIEW][TRY] name=" & viewName)

            Dim lineCount As Integer = 0
            Try
                If dv.DVLines2d IsNot Nothing Then lineCount = CInt(dv.DVLines2d.Count)
            Catch ex As Exception
                snapshot.Summary.ComErrorCount += 1
                Log("[DVGEOM2][LINE][ERROR] view=" & viewName & " idx=0 member=DVLines2d.Count message=" & OneLine(ex.Message))
                Return
            End Try

            If lineCount <= 0 Then
                Log("[DVGEOM2][VIEW][SKIP] name=" & viewName & " reason=no_DVLines2d")
                Return
            End If

            Log("[DVGEOM2][VIEW][SELECT] name=" & viewName & " dvLines=" & lineCount.ToString(CultureInfo.InvariantCulture))
            Log("[DVGEOM2][VIEW][LINES] view=" & viewName & " count=" & lineCount.ToString(CultureInfo.InvariantCulture))

            Dim viewInfo As New DVGeom2ViewInfo With {
                .SheetName = sheetName,
                .ViewName = viewName,
                .SheetObject = sheetObj,
                .ViewObject = dv,
                .TotalLines = lineCount
            }
            viewInfo.ScaleFactor = ReadScaleFactor(dv)
            Log("[DVGEOM2][VIEW][SCALE] value=" & If(String.IsNullOrWhiteSpace(viewInfo.ScaleFactor), "", viewInfo.ScaleFactor) &
                " source=" & If(String.IsNullOrWhiteSpace(viewInfo.ScaleFactor), "none", "ScaleFactor"))

            Dim rot As Double = InitValue
            Dim rotErr As String = ""
            If TryGetRotationAngleTyped(dv, rot, rotErr) Then
                viewInfo.RotationAngle = Fmt(rot)
                Log("[DVGEOM2][VIEW][ROTATION] angle=" & viewInfo.RotationAngle & " success=True")
            Else
                Log("[DVGEOM2][VIEW][ROTATION][WARN] message=" & OneLine(rotErr))
            End If

            snapshot.Summary.ViewCount += 1

            For li As Integer = 1 To lineCount
                Dim lineInfo = ExtractLine(snapshot, dv, sheetName, viewName, li)
                snapshot.Lines.Add(lineInfo)
                snapshot.Summary.LineCount += 1
                UpdateViewSummary(viewInfo, lineInfo)

                If verboseLines OrElse li <= 5 Then
                    Log(BuildLineLog(lineInfo))
                End If
            Next

            snapshot.Summary.UsableLineCount += viewInfo.UsableLines
            snapshot.Summary.ComErrorCount += viewInfo.ErrorCount
            snapshot.Views.Add(viewInfo)

            Log("[DVGEOM2][VIEW][BBOX][RAW] view=" & viewName & " xmin=" & FmtOpt(viewInfo.RawMinX) & " ymin=" & FmtOpt(viewInfo.RawMinY) &
                " xmax=" & FmtOpt(viewInfo.RawMaxX) & " ymax=" & FmtOpt(viewInfo.RawMaxY))
            Log("[DVGEOM2][VIEW][BBOX][SHEET] view=" & viewName & " xmin=" & FmtOpt(viewInfo.SheetMinX) & " ymin=" & FmtOpt(viewInfo.SheetMinY) &
                " xmax=" & FmtOpt(viewInfo.SheetMaxX) & " ymax=" & FmtOpt(viewInfo.SheetMaxY))
            Log("[DVGEOM2][VIEW][SUMMARY] view=" & viewName &
                " total=" & viewInfo.TotalLines.ToString(CultureInfo.InvariantCulture) &
                " usable=" & viewInfo.UsableLines.ToString(CultureInfo.InvariantCulture) &
                " horizontal=" & viewInfo.HorizontalLines.ToString(CultureInfo.InvariantCulture) &
                " vertical=" & viewInfo.VerticalLines.ToString(CultureInfo.InvariantCulture) &
                " inclined=" & viewInfo.InclinedLines.ToString(CultureInfo.InvariantCulture) &
                " degenerate=" & viewInfo.DegenerateLines.ToString(CultureInfo.InvariantCulture) &
                " errors=" & viewInfo.ErrorCount.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Function ExtractLine(snapshot As DVGeom2Snapshot, dv As DrawingView, sheetName As String, viewName As String, lineIndex As Integer) As DVGeom2LineInfo
            Dim info As New DVGeom2LineInfo With {.SheetName = sheetName, .ViewName = viewName, .LineIndex = lineIndex}
            info.SourceViewObject = dv
            Dim lineObj As Object = Nothing
            Try
                lineObj = dv.DVLines2d.Item(lineIndex)
                info.SourceLineObject = lineObj
            Catch ex As Exception
                info.ErrorMessage = "DVLines2d.Item: " & OneLine(ex.Message)
                info.Orientation = "degenerate"
                Log("[DVGEOM2][LINE][ERROR] view=" & viewName & " idx=" & lineIndex.ToString(CultureInfo.InvariantCulture) & " member=DVLines2d.Item message=" & OneLine(ex.Message))
                Return info
            End Try

            Dim err As String = ""
            Dim okPoints = TryGetDvLinePointsTyped(lineObj, info.RawStartX, info.RawStartY, info.RawEndX, info.RawEndY, err)
            If Not okPoints Then AppendError(info, "GetStartPoint/GetEndPoint: " & err)

            Dim okRange = TryGetDvLineRangeTyped(lineObj, info.RawRangeMinX, info.RawRangeMinY, info.RawRangeMaxX, info.RawRangeMaxY, err)
            If Not okRange Then AppendError(info, "Range: " & err)

            Dim okSheetStart = TryViewToSheetTyped(dv, info.RawStartX, info.RawStartY, info.SheetStartX, info.SheetStartY, err)
            If Not okSheetStart Then AppendError(info, "ViewToSheet(start): " & err)
            Dim okSheetEnd = TryViewToSheetTyped(dv, info.RawEndX, info.RawEndY, info.SheetEndX, info.SheetEndY, err)
            If Not okSheetEnd Then AppendError(info, "ViewToSheet(end): " & err)
            Dim okSheetRangeMin = TryViewToSheetTyped(dv, info.RawRangeMinX, info.RawRangeMinY, info.SheetRangeMinX, info.SheetRangeMinY, err)
            If Not okSheetRangeMin Then AppendError(info, "ViewToSheet(rangeMin): " & err)
            Dim okSheetRangeMax = TryViewToSheetTyped(dv, info.RawRangeMaxX, info.RawRangeMaxY, info.SheetRangeMaxX, info.SheetRangeMaxY, err)
            If Not okSheetRangeMax Then AppendError(info, "ViewToSheet(rangeMax): " & err)

            info.RawDx = info.RawEndX - info.RawStartX
            info.RawDy = info.RawEndY - info.RawStartY
            info.RawLength = Math.Sqrt(info.RawDx * info.RawDx + info.RawDy * info.RawDy)
            info.SheetDx = info.SheetEndX - info.SheetStartX
            info.SheetDy = info.SheetEndY - info.SheetStartY
            info.SheetLength = Math.Sqrt(info.SheetDx * info.SheetDx + info.SheetDy * info.SheetDy)

            Dim rawStillInit As Boolean = IsInit(info.RawStartX) OrElse IsInit(info.RawStartY) OrElse IsInit(info.RawEndX) OrElse IsInit(info.RawEndY)
            Dim sheetStillInit As Boolean = IsInit(info.SheetStartX) OrElse IsInit(info.SheetStartY) OrElse IsInit(info.SheetEndX) OrElse IsInit(info.SheetEndY)
            info.Usable = okPoints AndAlso okRange AndAlso okSheetStart AndAlso okSheetEnd AndAlso Not rawStillInit AndAlso Not sheetStillInit AndAlso info.RawLength > RawTolerance AndAlso info.SheetLength > SheetTolerance
            info.Orientation = ClassifyOrientation(info)
            If Not info.Usable AndAlso String.IsNullOrWhiteSpace(info.ErrorMessage) Then
                info.ErrorMessage = "line not usable"
            End If

            If Not String.IsNullOrWhiteSpace(info.ErrorMessage) Then
                Log("[DVGEOM2][LINE][ERROR] view=" & viewName & " idx=" & lineIndex.ToString(CultureInfo.InvariantCulture) & " member=DVLine2d message=" & OneLine(info.ErrorMessage))
            End If
            Return info
        End Function

        Private Function ExtractCircle(dv As DrawingView, sheetName As String, viewName As String, circleIndex As Integer) As DVGeom2CircleInfo
            Dim info As New DVGeom2CircleInfo With {.SheetName = sheetName, .ViewName = viewName, .CircleIndex = circleIndex, .SourceViewObject = dv}
            Log("[DVGEOM2][CIRCLE][TRY] view=" & viewName & " idx=" & circleIndex.ToString(CultureInfo.InvariantCulture))
            Dim circleObj As Object = Nothing
            Try
                circleObj = dv.DVCircles2d.Item(circleIndex)
                info.SourceCircleObject = circleObj
            Catch ex As Exception
                AppendCircleError(info, "DVCircles2d.Item: " & OneLine(ex.Message))
                Return info
            End Try

            Dim err As String = ""
            Dim okCenter = TryGetDvCircleCenterTyped(circleObj, info.RawCenterX, info.RawCenterY, err)
            If Not okCenter Then AppendCircleError(info, "GetCenterPoint: " & err)

            Dim okRange = TryGetDvCircleRangeTyped(circleObj, info.RawRangeMinX, info.RawRangeMinY, info.RawRangeMaxX, info.RawRangeMaxY, err)
            If Not okRange Then AppendCircleError(info, "Range: " & err)

            Dim okSheetCenter = TryViewToSheetTyped(dv, info.RawCenterX, info.RawCenterY, info.SheetCenterX, info.SheetCenterY, err)
            If Not okSheetCenter Then AppendCircleError(info, "ViewToSheet(center): " & err)
            Dim okSheetMin = TryViewToSheetTyped(dv, info.RawRangeMinX, info.RawRangeMinY, info.SheetRangeMinX, info.SheetRangeMinY, err)
            If Not okSheetMin Then AppendCircleError(info, "ViewToSheet(rangeMin): " & err)
            Dim okSheetMax = TryViewToSheetTyped(dv, info.RawRangeMaxX, info.RawRangeMaxY, info.SheetRangeMaxX, info.SheetRangeMaxY, err)
            If Not okSheetMax Then AppendCircleError(info, "ViewToSheet(rangeMax): " & err)

            Dim diaSource As String = ""
            info.RawDiameter = ReadCircleDiameter(circleObj, info.RawRangeMinX, info.RawRangeMinY, info.RawRangeMaxX, info.RawRangeMaxY, info.RawRadius, diaSource)
            info.DiameterSource = diaSource
            info.SheetDiameter = Math.Max(Math.Abs(info.SheetRangeMaxX - info.SheetRangeMinX), Math.Abs(info.SheetRangeMaxY - info.SheetRangeMinY))
            info.SheetRadius = info.SheetDiameter / 2.0R
            info.Usable = okCenter AndAlso okRange AndAlso okSheetCenter AndAlso okSheetMin AndAlso okSheetMax AndAlso info.RawDiameter > RawTolerance

            If info.Usable Then
                Log("[DVGEOM2][CIRCLE][CENTER][OK] idx=" & circleIndex.ToString(CultureInfo.InvariantCulture) &
                    " raw=(" & Fmt(info.RawCenterX) & ";" & Fmt(info.RawCenterY) & ")" &
                    " sheet=(" & Fmt(info.SheetCenterX) & ";" & Fmt(info.SheetCenterY) & ")")
                Log("[DVGEOM2][CIRCLE][RANGE][OK] idx=" & circleIndex.ToString(CultureInfo.InvariantCulture) &
                    " rawMin=(" & Fmt(info.RawRangeMinX) & ";" & Fmt(info.RawRangeMinY) & ")" &
                    " rawMax=(" & Fmt(info.RawRangeMaxX) & ";" & Fmt(info.RawRangeMaxY) & ")")
                Log("[DVGEOM2][CIRCLE][DIAMETER][OK] idx=" & circleIndex.ToString(CultureInfo.InvariantCulture) &
                    " diameterRaw=" & Fmt(info.RawDiameter) & " source=" & info.DiameterSource)
            Else
                Log("[DVGEOM2][CIRCLE][ERROR] view=" & viewName & " idx=" & circleIndex.ToString(CultureInfo.InvariantCulture) & " message=" & OneLine(info.ErrorMessage))
            End If
            Return info
        End Function

        Private Sub UpdateViewSummary(viewInfo As DVGeom2ViewInfo, lineInfo As DVGeom2LineInfo)
            If lineInfo.Usable Then
                viewInfo.UsableLines += 1
                ExpandBBox(viewInfo.RawMinX, viewInfo.RawMaxX, lineInfo.RawRangeMinX, lineInfo.RawRangeMaxX)
                ExpandBBox(viewInfo.RawMinY, viewInfo.RawMaxY, lineInfo.RawRangeMinY, lineInfo.RawRangeMaxY)
                ExpandBBox(viewInfo.SheetMinX, viewInfo.SheetMaxX, Math.Min(lineInfo.SheetStartX, lineInfo.SheetEndX), Math.Max(lineInfo.SheetStartX, lineInfo.SheetEndX))
                ExpandBBox(viewInfo.SheetMinY, viewInfo.SheetMaxY, Math.Min(lineInfo.SheetStartY, lineInfo.SheetEndY), Math.Max(lineInfo.SheetStartY, lineInfo.SheetEndY))
            Else
                viewInfo.ErrorCount += 1
            End If

            Select Case lineInfo.Orientation
                Case "horizontal" : viewInfo.HorizontalLines += 1
                Case "vertical" : viewInfo.VerticalLines += 1
                Case "inclined" : viewInfo.InclinedLines += 1
                Case Else : viewInfo.DegenerateLines += 1
            End Select
        End Sub

        Private Shared Sub ExpandBBox(ByRef minValue As Double?, ByRef maxValue As Double?, a As Double, b As Double)
            Dim lo As Double = Math.Min(a, b)
            Dim hi As Double = Math.Max(a, b)
            If Not minValue.HasValue OrElse lo < minValue.Value Then minValue = lo
            If Not maxValue.HasValue OrElse hi > maxValue.Value Then maxValue = hi
        End Sub

        Private Function TryGetDvLinePointsTyped(lineObj As Object,
                                                 ByRef x1 As Double,
                                                 ByRef y1 As Double,
                                                 ByRef x2 As Double,
                                                 ByRef y2 As Double,
                                                 ByRef err As String) As Boolean
            x1 = InitValue : y1 = InitValue : x2 = InitValue : y2 = InitValue : err = ""
            Try
                Dim line As DVLine2d = CType(lineObj, DVLine2d)
                line.GetStartPoint(x1, y1)
                line.GetEndPoint(x2, y2)
                If IsInit(x1) OrElse IsInit(y1) OrElse IsInit(x2) OrElse IsInit(y2) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Function TryGetDvLineRangeTyped(lineObj As Object,
                                                ByRef xmin As Double,
                                                ByRef ymin As Double,
                                                ByRef xmax As Double,
                                                ByRef ymax As Double,
                                                ByRef err As String) As Boolean
            xmin = InitValue : ymin = InitValue : xmax = InitValue : ymax = InitValue : err = ""
            Try
                Dim line As DVLine2d = CType(lineObj, DVLine2d)
                line.Range(xmin, ymin, xmax, ymax)
                If IsInit(xmin) OrElse IsInit(ymin) OrElse IsInit(xmax) OrElse IsInit(ymax) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Function TryGetDvCircleCenterTyped(circleObj As Object,
                                                   ByRef cx As Double,
                                                   ByRef cy As Double,
                                                   ByRef err As String) As Boolean
            cx = InitValue : cy = InitValue : err = ""
            Try
                Dim circle As DVCircle2d = CType(circleObj, DVCircle2d)
                circle.GetCenterPoint(cx, cy)
                If IsInit(cx) OrElse IsInit(cy) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Function TryGetDvCircleRangeTyped(circleObj As Object,
                                                  ByRef xmin As Double,
                                                  ByRef ymin As Double,
                                                  ByRef xmax As Double,
                                                  ByRef ymax As Double,
                                                  ByRef err As String) As Boolean
            xmin = InitValue : ymin = InitValue : xmax = InitValue : ymax = InitValue : err = ""
            Try
                Dim circle As DVCircle2d = CType(circleObj, DVCircle2d)
                circle.Range(xmin, ymin, xmax, ymax)
                If IsInit(xmin) OrElse IsInit(ymin) OrElse IsInit(xmax) OrElse IsInit(ymax) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Function TryViewToSheetTyped(dvObj As Object,
                                             xView As Double,
                                             yView As Double,
                                             ByRef xSheet As Double,
                                             ByRef ySheet As Double,
                                             ByRef err As String) As Boolean
            xSheet = InitValue : ySheet = InitValue : err = ""
            Try
                Dim dv As DrawingView = CType(dvObj, DrawingView)
                dv.ViewToSheet(xView, yView, xSheet, ySheet)
                If IsInit(xSheet) OrElse IsInit(ySheet) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Function TryGetRotationAngleTyped(dvObj As Object,
                                                  ByRef rot As Double,
                                                  ByRef err As String) As Boolean
            rot = InitValue : err = ""
            Try
                Dim dv As DrawingView = CType(dvObj, DrawingView)
                dv.GetRotationAngle(rot)
                If IsInit(rot) Then
                    err = "ByRef not modified"
                    Return False
                End If
                Return True
            Catch ex As Exception
                err = OneLine(ex.Message)
                Return False
            End Try
        End Function

        Private Shared Function ClassifyOrientation(info As DVGeom2LineInfo) As String
            If info.RawLength <= RawTolerance OrElse info.SheetLength <= SheetTolerance Then Return "degenerate"
            If Math.Abs(info.SheetDy) <= SheetTolerance AndAlso Math.Abs(info.SheetDx) > SheetTolerance Then Return "horizontal"
            If Math.Abs(info.SheetDx) <= SheetTolerance AndAlso Math.Abs(info.SheetDy) > SheetTolerance Then Return "vertical"
            Return "inclined"
        End Function

        Private Sub WriteArtifacts(snapshot As DVGeom2Snapshot)
            Dim ts As String = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
            snapshot.LinesCsvPath = Path.Combine(snapshot.LogsFolder, "dvgeom2_lines_" & ts & ".csv")
            snapshot.SummaryPath = Path.Combine(snapshot.LogsFolder, "dvgeom2_summary_" & ts & ".txt")

            Dim csvBuilder As New StringBuilder()
            csvBuilder.AppendLine("SheetName;ViewName;LineIndex;Orientation;RawStartX;RawStartY;RawEndX;RawEndY;RawDx;RawDy;RawLength;SheetStartX;SheetStartY;SheetEndX;SheetEndY;SheetDx;SheetDy;SheetLength;RawRangeMinX;RawRangeMinY;RawRangeMaxX;RawRangeMaxY;SheetRangeMinX;SheetRangeMinY;SheetRangeMaxX;SheetRangeMaxY;Usable;ErrorMessage")
            For Each item As DVGeom2LineInfo In snapshot.Lines
                Dim fields As New System.Collections.Generic.List(Of String)()
                fields.Add(Csv(item.SheetName))
                fields.Add(Csv(item.ViewName))
                fields.Add(item.LineIndex.ToString(CultureInfo.InvariantCulture))
                fields.Add(Csv(item.Orientation))
                fields.Add(Fmt(item.RawStartX))
                fields.Add(Fmt(item.RawStartY))
                fields.Add(Fmt(item.RawEndX))
                fields.Add(Fmt(item.RawEndY))
                fields.Add(Fmt(item.RawDx))
                fields.Add(Fmt(item.RawDy))
                fields.Add(Fmt(item.RawLength))
                fields.Add(Fmt(item.SheetStartX))
                fields.Add(Fmt(item.SheetStartY))
                fields.Add(Fmt(item.SheetEndX))
                fields.Add(Fmt(item.SheetEndY))
                fields.Add(Fmt(item.SheetDx))
                fields.Add(Fmt(item.SheetDy))
                fields.Add(Fmt(item.SheetLength))
                fields.Add(Fmt(item.RawRangeMinX))
                fields.Add(Fmt(item.RawRangeMinY))
                fields.Add(Fmt(item.RawRangeMaxX))
                fields.Add(Fmt(item.RawRangeMaxY))
                fields.Add(Fmt(item.SheetRangeMinX))
                fields.Add(Fmt(item.SheetRangeMinY))
                fields.Add(Fmt(item.SheetRangeMaxX))
                fields.Add(Fmt(item.SheetRangeMaxY))
                fields.Add(item.Usable.ToString())
                fields.Add(Csv(item.ErrorMessage))
                csvBuilder.AppendLine(String.Join(";", fields.ToArray()))
            Next
            File.WriteAllText(snapshot.LinesCsvPath, csvBuilder.ToString(), Encoding.UTF8)

            Dim sb As New StringBuilder()
            sb.AppendLine("[DVGEOM2][SUMMARY][DOC] sheets=" & snapshot.Summary.SheetCount.ToString(CultureInfo.InvariantCulture) &
                          " views=" & snapshot.Summary.ViewCount.ToString(CultureInfo.InvariantCulture) &
                          " lines=" & snapshot.Summary.LineCount.ToString(CultureInfo.InvariantCulture) &
                          " usable=" & snapshot.Summary.UsableLineCount.ToString(CultureInfo.InvariantCulture) &
                          " comErrors=" & snapshot.Summary.ComErrorCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("DftPath=" & snapshot.DftPath)
            sb.AppendLine("LinesCsv=" & snapshot.LinesCsvPath)
            For Each v In snapshot.Views
                sb.AppendLine("[DVGEOM2][VIEW][SUMMARY] view=" & v.ViewName &
                              " total=" & v.TotalLines.ToString(CultureInfo.InvariantCulture) &
                              " usable=" & v.UsableLines.ToString(CultureInfo.InvariantCulture) &
                              " horizontal=" & v.HorizontalLines.ToString(CultureInfo.InvariantCulture) &
                              " vertical=" & v.VerticalLines.ToString(CultureInfo.InvariantCulture) &
                              " inclined=" & v.InclinedLines.ToString(CultureInfo.InvariantCulture) &
                              " degenerate=" & v.DegenerateLines.ToString(CultureInfo.InvariantCulture) &
                              " errors=" & v.ErrorCount.ToString(CultureInfo.InvariantCulture))
            Next
            File.WriteAllText(snapshot.SummaryPath, sb.ToString(), Encoding.UTF8)
            Log("[DVGEOM2][ARTIFACT][CSV] path=" & snapshot.LinesCsvPath)
            Log("[DVGEOM2][ARTIFACT][SUMMARY] path=" & snapshot.SummaryPath)
        End Sub

        Private Sub WriteCircleArtifacts(snapshot As DVGeom2CircleSnapshot)
            Dim ts As String = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
            snapshot.CirclesCsvPath = Path.Combine(snapshot.LogsFolder, "dvgeom2_circles_" & ts & ".csv")
            Dim sb As New StringBuilder()
            sb.AppendLine("SheetName;ViewName;CircleIndex;RawCenterX;RawCenterY;SheetCenterX;SheetCenterY;RawRadius;RawDiameter;SheetRadius;SheetDiameter;RawRangeMinX;RawRangeMinY;RawRangeMaxX;RawRangeMaxY;SheetRangeMinX;SheetRangeMinY;SheetRangeMaxX;SheetRangeMaxY;Usable;ErrorMessage")
            For Each item As DVGeom2CircleInfo In snapshot.Circles
                Dim fields As New System.Collections.Generic.List(Of String)()
                fields.Add(Csv(item.SheetName))
                fields.Add(Csv(item.ViewName))
                fields.Add(item.CircleIndex.ToString(CultureInfo.InvariantCulture))
                fields.Add(Fmt(item.RawCenterX))
                fields.Add(Fmt(item.RawCenterY))
                fields.Add(Fmt(item.SheetCenterX))
                fields.Add(Fmt(item.SheetCenterY))
                fields.Add(Fmt(item.RawRadius))
                fields.Add(Fmt(item.RawDiameter))
                fields.Add(Fmt(item.SheetRadius))
                fields.Add(Fmt(item.SheetDiameter))
                fields.Add(Fmt(item.RawRangeMinX))
                fields.Add(Fmt(item.RawRangeMinY))
                fields.Add(Fmt(item.RawRangeMaxX))
                fields.Add(Fmt(item.RawRangeMaxY))
                fields.Add(Fmt(item.SheetRangeMinX))
                fields.Add(Fmt(item.SheetRangeMinY))
                fields.Add(Fmt(item.SheetRangeMaxX))
                fields.Add(Fmt(item.SheetRangeMaxY))
                fields.Add(item.Usable.ToString())
                fields.Add(Csv(item.ErrorMessage))
                sb.AppendLine(String.Join(";", fields.ToArray()))
            Next
            File.WriteAllText(snapshot.CirclesCsvPath, sb.ToString(), Encoding.UTF8)
            Log("[DVGEOM2][ARTIFACT][CIRCLES_CSV] path=" & snapshot.CirclesCsvPath)
        End Sub

        Private Shared Function ReadScaleFactor(dv As DrawingView) As String
            Try
                Return CDbl(dv.ScaleFactor).ToString("0.############", CultureInfo.InvariantCulture)
            Catch
                Return ""
            End Try
        End Function

        Private Shared Function SafeDraftPath(draftDoc As DraftDocument) As String
            Try
                Dim full As String = CStr(draftDoc.FullName)
                If Not String.IsNullOrWhiteSpace(full) Then Return full
            Catch
            End Try
            Return "(active draft)"
        End Function

        Private Shared Function SafeName(obj As Object, fallback As String) As String
            Try
                Dim name As String = CStr(obj.Name)
                If Not String.IsNullOrWhiteSpace(name) Then Return name
            Catch
            End Try
            Return fallback
        End Function

        Private Sub Log(line As String)
            Try
                If _log IsNot Nothing Then _log(line)
            Catch
            End Try
        End Sub

        Private Shared Sub AppendError(info As DVGeom2LineInfo, msg As String)
            If String.IsNullOrWhiteSpace(info.ErrorMessage) Then
                info.ErrorMessage = msg
            Else
                info.ErrorMessage &= " | " & msg
            End If
        End Sub

        Private Shared Sub AppendCircleError(info As DVGeom2CircleInfo, msg As String)
            If String.IsNullOrWhiteSpace(info.ErrorMessage) Then
                info.ErrorMessage = msg
            Else
                info.ErrorMessage &= " | " & msg
            End If
        End Sub

        Private Shared Function ReadCircleDiameter(circleObj As Object,
                                                   rawMinX As Double,
                                                   rawMinY As Double,
                                                   rawMaxX As Double,
                                                   rawMaxY As Double,
                                                   ByRef rawRadius As Double,
                                                   ByRef source As String) As Double
            rawRadius = 0.0R
            source = ""
            Try
                Dim circle As DVCircle2d = CType(circleObj, DVCircle2d)
                Dim d = CDbl(circle.Diameter)
                If d > RawTolerance Then
                    rawRadius = d / 2.0R
                    source = "Diameter"
                    Return d
                End If
            Catch
            End Try

            Try
                Dim circle As DVCircle2d = CType(circleObj, DVCircle2d)
                Dim r = CDbl(circle.Radius)
                If r > RawTolerance Then
                    rawRadius = r
                    source = "Radius"
                    Return r * 2.0R
                End If
            Catch
            End Try

            Dim dx As Double = Math.Abs(rawMaxX - rawMinX)
            Dim dy As Double = Math.Abs(rawMaxY - rawMinY)
            Dim diameter As Double = Math.Max(dx, dy)
            rawRadius = diameter / 2.0R
            source = "Range"
            Return diameter
        End Function

        Private Shared Function BuildLineLog(line As DVGeom2LineInfo) As String
            Return "[DVGEOM2][LINE] view=" & line.ViewName &
                   " idx=" & line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                   " orientation=" & line.Orientation &
                   " rawStart=(" & Fmt(line.RawStartX) & ";" & Fmt(line.RawStartY) & ")" &
                   " rawEnd=(" & Fmt(line.RawEndX) & ";" & Fmt(line.RawEndY) & ")" &
                   " sheetStart=(" & Fmt(line.SheetStartX) & ";" & Fmt(line.SheetStartY) & ")" &
                   " sheetEnd=(" & Fmt(line.SheetEndX) & ";" & Fmt(line.SheetEndY) & ")" &
                   " lengthRaw=" & Fmt(line.RawLength) &
                   " lengthSheet=" & Fmt(line.SheetLength)
        End Function

        Private Shared Function IsInit(value As Double) As Boolean
            Return Math.Abs(value - InitValue) < 0.0000000001R
        End Function

        Private Shared Function Fmt(value As Double) As String
            Return value.ToString("0.############", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function FmtOpt(value As Double?) As String
            If Not value.HasValue Then Return ""
            Return Fmt(value.Value)
        End Function

        Private Shared Function Csv(value As String) As String
            Dim s As String = If(value, "")
            If s.Contains(";") OrElse s.Contains("""") OrElse s.Contains(vbCr) OrElse s.Contains(vbLf) Then
                Return """" & s.Replace("""", """""") & """"
            End If
            Return s
        End Function

        Private Shared Function OneLine(value As String) As String
            Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
        End Function
    End Class
End Namespace
