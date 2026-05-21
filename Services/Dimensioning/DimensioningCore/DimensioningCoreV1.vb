Option Strict Off

Imports System.Globalization
Imports System.Linq
Imports Extraer_dft_dxf_flatdxf.DimensioningLab
Imports SolidEdgeDraft
Imports SolidEdgeFrameworkSupport

Namespace DimensioningCore
    Public NotInheritable Class DimensioningCoreV1
        Private Const OffsetSheet As Double = 0.02R
        Private Const OffsetSecondLevel As Double = 0.03R
        Private Const MinTotalRatio As Double = 0.85R
        Private Const MaxInclinedRatio As Double = 0.2R
        Private Const Tol As Double = 0.0000001R
        Private Const ValueTolerance As Double = 0.0005R
        Private ReadOnly _log As Action(Of String)

        Public Sub New(Optional log As Action(Of String) = Nothing)
            _log = log
        End Sub

        Public Function RunDimCoreV1(draftDoc As DraftDocument,
                                     snapshot As DVGeom2Snapshot,
                                     mode As DimCoreMode) As DimCoreResult
            Dim result As New DimCoreResult()
            Log("[DIMCORE][ENTER]")
            Log("[DIMCORE][MODE] mode=" & mode.ToString())
            Log("[DIMCORE][DOC] path=" & If(snapshot Is Nothing, "", snapshot.DftPath))

            If draftDoc Is Nothing Then
                result.Success = False
                result.Reason = "draft_missing"
                Finish(result)
                Return result
            End If

            If snapshot Is Nothing Then
                result.Success = False
                result.Reason = "dvgeom2_snapshot_missing"
                Finish(result)
                Return result
            End If

            Log("[DIMCORE][SOURCE] source=DVGEOM2 lines=" & snapshot.Summary.LineCount.ToString(CultureInfo.InvariantCulture) &
                " usable=" & snapshot.Summary.UsableLineCount.ToString(CultureInfo.InvariantCulture) &
                " comErrors=" & snapshot.Summary.ComErrorCount.ToString(CultureInfo.InvariantCulture))

            Dim candidates = BuildCandidatesFromDvGeom2(snapshot, result)
            If candidates.Count = 0 Then
                result.Success = False
                result.Reason = "no_orthogonal_view_candidates"
                Finish(result)
                Return result
            End If

            Dim toProcess As IEnumerable(Of DimCoreViewCandidate) = candidates
            If mode = DimCoreMode.TestOneView Then toProcess = candidates.Take(1)

            For Each vc As DimCoreViewCandidate In toProcess
                Dim sheet As Sheet = TryCast(vc.View.SheetObject, Sheet)
                If sheet Is Nothing Then
                    Log("[DIMCORE][VIEW][SKIP] view=" & vc.Name & " reason=sheet_object_missing")
                    Continue For
                End If

                Dim dims As Dimensions = Nothing
                If mode <> DimCoreMode.Preview Then
                    Try
                        Try : sheet.Activate() : Catch : End Try
                        dims = CType(sheet.Dimensions, Dimensions)
                    Catch ex As Exception
                        result.Success = False
                        result.Reason = "sheet_dimensions_unavailable"
                        Log("[DIMCORE][DIM][FAIL] method=Sheet.Dimensions message=" & OneLine(ex.Message))
                        Continue For
                    End Try
                End If

                Dim sheetArea As BoundingBox2D = DimensionPlacementService.TryGetSheetWorkArea(sheet, Sub(m) Log(m))
                LogUsableArea(sheetArea)
                LogExistingDimensions(sheet)
                Dim h = SelectHorizontalTotal(vc)
                Dim v = SelectVerticalTotal(vc)
                If h Is Nothing OrElse v Is Nothing Then Continue For

                Dim hp = ComputeHorizontalPlacement(vc, h, sheetArea)
                Dim vp = ComputeVerticalPlacement(vc, v, sheetArea)
                Log("[DIMCORE][PLACEMENT][H] view=" & vc.Name & " side=" & hp.Side & " x=" & Fmt(hp.X) & " y=" & Fmt(hp.Y) & " offset=" & Fmt(hp.Offset))
                Log("[DIMCORE][PLACEMENT][V] view=" & vc.Name & " side=" & vp.Side & " x=" & Fmt(vp.X) & " y=" & Fmt(vp.Y) & " offset=" & Fmt(vp.Offset))

                If mode = DimCoreMode.Preview Then Continue For

                CreateDimension(draftDoc, dims, h, hp, vc, "H", result)
                CreateDimension(draftDoc, dims, v, vp, vc, "V", result)

                Try : draftDoc.UpdateAll(True) : Catch : End Try
            Next

            If mode = DimCoreMode.Preview Then
                result.Success = True
                result.Reason = "preview_completed"
            ElseIf result.DimsOk >= 2 AndAlso result.ValuesOk >= 2 AndAlso result.PlacementsOk >= 2 Then
                result.Success = True
                result.Reason = "dimension_value_and_placement_ok"
            ElseIf result.DimsOk >= 2 AndAlso result.ValuesOk >= 2 Then
                result.Success = False
                result.Reason = "dimension_value_ok_placement_failed"
            ElseIf result.ViewsAccepted > 0 Then
                result.Success = False
                result.Reason = "geometry_ok_dimension_method_failed"
            Else
                result.Success = False
                result.Reason = "no_dimensions_created"
            End If
            Finish(result)
            Return result
        End Function

        Private Function BuildCandidatesFromDvGeom2(snapshot As DVGeom2Snapshot, result As DimCoreResult) As List(Of DimCoreViewCandidate)
            Dim out As New List(Of DimCoreViewCandidate)()
            For Each v As DVGeom2ViewInfo In snapshot.Views
                If v Is Nothing Then Continue For
                result.ViewsEvaluated += 1
                Dim total As Integer = Math.Max(v.TotalLines, 1)
                Dim ratio As Double = CDbl(v.InclinedLines) / CDbl(total)
                Log("[DIMCORE][VIEW][EVAL] view=" & v.ViewName &
                    " total=" & v.TotalLines.ToString(CultureInfo.InvariantCulture) &
                    " usable=" & v.UsableLines.ToString(CultureInfo.InvariantCulture) &
                    " horizontal=" & v.HorizontalLines.ToString(CultureInfo.InvariantCulture) &
                    " vertical=" & v.VerticalLines.ToString(CultureInfo.InvariantCulture) &
                    " inclined=" & v.InclinedLines.ToString(CultureInfo.InvariantCulture) &
                    " inclinedRatio=" & Fmt(ratio))

                If ratio > MaxInclinedRatio Then
                    Log("[DIMCORE][VIEW][SKIP] view=" & v.ViewName & " reason=probably_isometric_or_inclined")
                    Continue For
                End If
                If v.UsableLines <= 0 OrElse v.HorizontalLines <= 0 OrElse v.VerticalLines <= 0 Then
                    Log("[DIMCORE][VIEW][SKIP] view=" & v.ViewName & " reason=missing_horizontal_or_vertical_lines")
                    Continue For
                End If
                If Not v.SheetMinX.HasValue OrElse Not v.SheetMaxX.HasValue OrElse Not v.SheetMinY.HasValue OrElse Not v.SheetMaxY.HasValue Then
                    Log("[DIMCORE][VIEW][SKIP] view=" & v.ViewName & " reason=missing_bbox")
                    Continue For
                End If

                Dim vc As New DimCoreViewCandidate With {.View = v, .InclinedRatio = ratio}
                vc.Lines.AddRange(snapshot.Lines.Where(Function(l) l IsNot Nothing AndAlso l.Usable AndAlso
                                                               String.Equals(l.ViewName, v.ViewName, StringComparison.OrdinalIgnoreCase) AndAlso
                                                               String.Equals(l.SheetName, v.SheetName, StringComparison.OrdinalIgnoreCase)))
                out.Add(vc)
                result.ViewsAccepted += 1
                Log("[DIMCORE][VIEW][ACCEPT] view=" & v.ViewName & " reason=orthogonal")
            Next
            Return out
        End Function

        Private Function SelectHorizontalTotal(vc As DimCoreViewCandidate) As DimCoreLineCandidate
            Dim width As Double = Math.Max(Tol, vc.View.SheetMaxX.Value - vc.View.SheetMinX.Value)
            Dim candidates = vc.Lines.Where(Function(l) String.Equals(l.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase) AndAlso l.SheetLength > Tol).
                Select(Function(l) New DimCoreLineCandidate With {.Line = l, .Ratio = l.SheetLength / width, .Coordinate = (l.SheetStartY + l.SheetEndY) / 2.0R}).
                OrderByDescending(Function(c) c.Ratio >= MinTotalRatio).
                ThenByDescending(Function(c) c.Line.SheetLength).
                ThenByDescending(Function(c) c.Coordinate).
                ToList()
            If candidates.Count = 0 Then Return Nothing
            Dim best = candidates(0)
            Log("[DIMCORE][H_TOTAL][CANDIDATE] view=" & vc.Name & " idx=" & best.Line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " sheetLength=" & Fmt(best.Line.SheetLength) & " rawLength=" & Fmt(best.Line.RawLength) & " ratio=" & Fmt(best.Ratio) & " y=" & Fmt(best.Coordinate))
            If best.Ratio < MinTotalRatio Then Log("[DIMCORE][H_TOTAL][WARN] view=" & vc.Name & " reason=no_line_reaches_bbox_width ratioMax=" & Fmt(best.Ratio))
            Log("[DIMCORE][H_TOTAL][SELECT] view=" & vc.Name & " idx=" & best.Line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " reason=longest_horizontal_near_bbox_width sheetStart=(" & Fmt(best.Line.SheetStartX) & ";" & Fmt(best.Line.SheetStartY) & ")" &
                " sheetEnd=(" & Fmt(best.Line.SheetEndX) & ";" & Fmt(best.Line.SheetEndY) & ")" &
                " rawStart=(" & Fmt(best.Line.RawStartX) & ";" & Fmt(best.Line.RawStartY) & ")" &
                " rawEnd=(" & Fmt(best.Line.RawEndX) & ";" & Fmt(best.Line.RawEndY) & ")")
            Return best
        End Function

        Private Function SelectVerticalTotal(vc As DimCoreViewCandidate) As DimCoreLineCandidate
            Dim height As Double = Math.Max(Tol, vc.View.SheetMaxY.Value - vc.View.SheetMinY.Value)
            Dim candidates = vc.Lines.Where(Function(l) String.Equals(l.Orientation, "vertical", StringComparison.OrdinalIgnoreCase) AndAlso l.SheetLength > Tol).
                Select(Function(l) New DimCoreLineCandidate With {.Line = l, .Ratio = l.SheetLength / height, .Coordinate = (l.SheetStartX + l.SheetEndX) / 2.0R}).
                OrderByDescending(Function(c) c.Ratio >= MinTotalRatio).
                ThenByDescending(Function(c) c.Line.SheetLength).
                ThenBy(Function(c) c.Coordinate).
                ToList()
            If candidates.Count = 0 Then Return Nothing
            Dim best = candidates(0)
            Log("[DIMCORE][V_TOTAL][CANDIDATE] view=" & vc.Name & " idx=" & best.Line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " sheetLength=" & Fmt(best.Line.SheetLength) & " rawLength=" & Fmt(best.Line.RawLength) & " ratio=" & Fmt(best.Ratio) & " x=" & Fmt(best.Coordinate))
            If best.Ratio < MinTotalRatio Then Log("[DIMCORE][V_TOTAL][WARN] view=" & vc.Name & " reason=no_line_reaches_bbox_height ratioMax=" & Fmt(best.Ratio))
            Log("[DIMCORE][V_TOTAL][SELECT] view=" & vc.Name & " idx=" & best.Line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " reason=longest_vertical_near_bbox_height sheetStart=(" & Fmt(best.Line.SheetStartX) & ";" & Fmt(best.Line.SheetStartY) & ")" &
                " sheetEnd=(" & Fmt(best.Line.SheetEndX) & ";" & Fmt(best.Line.SheetEndY) & ")" &
                " rawStart=(" & Fmt(best.Line.RawStartX) & ";" & Fmt(best.Line.RawStartY) & ")" &
                " rawEnd=(" & Fmt(best.Line.RawEndX) & ";" & Fmt(best.Line.RawEndY) & ")")
            Return best
        End Function

        Private Function ComputeHorizontalPlacement(vc As DimCoreViewCandidate, line As DimCoreLineCandidate, sheetArea As BoundingBox2D) As DimCorePlacementResult
            Dim topY = vc.View.SheetMaxY.Value + OffsetSheet
            Dim bottomY = vc.View.SheetMinY.Value - OffsetSheet
            Dim centerX As Double = (line.Line.SheetStartX + line.Line.SheetEndX) / 2.0R
            Log("[DIMCORE][PLACE][H][BBOX] view=" & vc.Name &
                " minX=" & Fmt(vc.View.SheetMinX.Value) &
                " minY=" & Fmt(vc.View.SheetMinY.Value) &
                " maxX=" & Fmt(vc.View.SheetMaxX.Value) &
                " maxY=" & Fmt(vc.View.SheetMaxY.Value))
            Log("[DIMCORE][PLACE][H][CANDIDATE] side=top x=" & Fmt(centerX) & " y=" & Fmt(topY))
            Log("[DIMCORE][PLACE][H][CANDIDATE] side=bottom x=" & Fmt(centerX) & " y=" & Fmt(bottomY))
            Dim topInside As Boolean = IsInsideUsable(centerX, topY, sheetArea)
            Dim bottomInside As Boolean = IsInsideUsable(centerX, bottomY, sheetArea)
            Dim useTop As Boolean = topInside OrElse Not bottomInside
            Dim lineY As Double = (line.Line.SheetStartY + line.Line.SheetEndY) / 2.0R
            Dim y As Double = If(useTop, topY, bottomY)
            Dim outside = IsPlacementOutsideBBox("H", If(useTop, "top", "bottom"), centerX, y, vc.View)
            Log("[DIMCORE][PLACE][H][SELECT] side=" & If(useTop, "top", "bottom") & " x=" & Fmt(centerX) & " y=" & Fmt(y) & " reason=outside_bbox")
            Log("[DIMCORE][PLACE][H][CHECK] outsideBBox=" & outside.ToString())
            Log("[DIMCORE][PLACE][CHECK_USABLE] orientation=H insideUsable=" & IsInsideUsable(centerX, y, sheetArea).ToString())
            Dim absTrack = Math.Max(0.001R, Math.Abs(y - lineY))
            Dim preferred = If(useTop, absTrack, -absTrack)
            Return New DimCorePlacementResult With {
                .Orientation = "H",
                .Side = If(useTop, "top", "bottom"),
                .X = centerX,
                .Y = y,
                .Offset = OffsetSheet,
                .TrackDistance = preferred,
                .PreferredTrackDistance = preferred,
                .AlternateTrackDistance = -preferred,
                .OutsideBBox = outside,
                .InsideUsable = IsInsideUsable(centerX, y, sheetArea)
            }
        End Function

        Private Function ComputeVerticalPlacement(vc As DimCoreViewCandidate, line As DimCoreLineCandidate, sheetArea As BoundingBox2D) As DimCorePlacementResult
            Dim leftX = vc.View.SheetMinX.Value - OffsetSheet
            Dim rightX = vc.View.SheetMaxX.Value + OffsetSheet
            Dim centerY As Double = (line.Line.SheetStartY + line.Line.SheetEndY) / 2.0R
            Log("[DIMCORE][PLACE][V][BBOX] view=" & vc.Name &
                " minX=" & Fmt(vc.View.SheetMinX.Value) &
                " minY=" & Fmt(vc.View.SheetMinY.Value) &
                " maxX=" & Fmt(vc.View.SheetMaxX.Value) &
                " maxY=" & Fmt(vc.View.SheetMaxY.Value))
            Log("[DIMCORE][PLACE][V][CANDIDATE] side=left x=" & Fmt(leftX) & " y=" & Fmt(centerY))
            Log("[DIMCORE][PLACE][V][CANDIDATE] side=right x=" & Fmt(rightX) & " y=" & Fmt(centerY))
            Dim leftInside As Boolean = IsInsideUsable(leftX, centerY, sheetArea)
            Dim rightInside As Boolean = IsInsideUsable(rightX, centerY, sheetArea)
            Dim useLeft As Boolean = leftInside OrElse Not rightInside
            Dim lineX As Double = (line.Line.SheetStartX + line.Line.SheetEndX) / 2.0R
            Dim x As Double = If(useLeft, leftX, rightX)
            Dim outside = IsPlacementOutsideBBox("V", If(useLeft, "left", "right"), x, centerY, vc.View)
            Log("[DIMCORE][PLACE][V][SELECT] side=" & If(useLeft, "left", "right") & " x=" & Fmt(x) & " y=" & Fmt(centerY) & " reason=outside_bbox")
            Log("[DIMCORE][PLACE][V][CHECK] outsideBBox=" & outside.ToString())
            Log("[DIMCORE][PLACE][CHECK_USABLE] orientation=V insideUsable=" & IsInsideUsable(x, centerY, sheetArea).ToString())
            Dim absTrack = Math.Max(0.001R, Math.Abs(x - lineX))
            Dim preferred = If(useLeft, -absTrack, absTrack)
            Return New DimCorePlacementResult With {
                .Orientation = "V",
                .Side = If(useLeft, "left", "right"),
                .X = x,
                .Y = centerY,
                .Offset = OffsetSheet,
                .TrackDistance = preferred,
                .PreferredTrackDistance = preferred,
                .AlternateTrackDistance = -preferred,
                .OutsideBBox = outside,
                .InsideUsable = IsInsideUsable(x, centerY, sheetArea)
            }
        End Function

        Private Sub CreateDimension(draftDoc As DraftDocument, dims As Dimensions, line As DimCoreLineCandidate, placement As DimCorePlacementResult, vc As DimCoreViewCandidate, axis As String, result As DimCoreResult)
            result.DimsTried += 1
            Dim method As String = "AddLength"
            Log("[DIMCORE][DIM][" & axis & "][TRY] method=" & method & " view=" & line.Line.ViewName & " lineIdx=" & line.Line.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " placeX=" & Fmt(placement.X) & " placeY=" & Fmt(placement.Y))
            Try
                Dim source As Object = line.Line.SourceLineObject
                If source Is Nothing Then Throw New InvalidOperationException("DVGEOM2 line has no SourceLineObject")
                Dim refObj As Object = source
                Try : refObj = CallByName(source, "Reference", CallType.Get) : Catch : End Try

                Dim dimObj As Dimension = dims.AddLength(refObj)
                If dimObj Is Nothing Then Throw New InvalidOperationException("AddLength returned Nothing")
                Log("[DIMCORE][STYLE][SKIP] reason=not_in_this_iteration")

                TryCenterDimensionText(dimObj, axis)
                Dim placementOk = MoveDimensionExterior(draftDoc, dimObj, placement, vc, axis)

                Dim value As Double = ReadDimensionValue(dimObj)
                Dim status As String = ReadDimensionStatus(dimObj)
                Dim diff As Double = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - line.Line.RawLength))
                Dim valueOk As Boolean = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                If valueOk Then result.ValuesOk += 1
                Log("[DIMCORE][DIM][" & axis & "][OK] method=" & method & " value=" & Fmt(value) & " status=" & status)
                Log("[DIMCORE][DIM][VERIFY] orientation=" & axis &
                    " value=" & Fmt(value) &
                    " expectedRaw=" & Fmt(line.Line.RawLength) &
                    " expectedSheet=" & Fmt(line.Line.SheetLength) &
                    " status=" & status)
                Log("[DIMCORE][VERIFY][" & axis & "] value=" & Fmt(value) & " expectedRaw=" & Fmt(line.Line.RawLength) & " diff=" & Fmt(diff) & " ok=" & valueOk.ToString())
                If placementOk Then
                    result.PlacementsOk += 1
                Else
                    result.PlacementsFail += 1
                End If
                result.DimsOk += 1
            Catch ex As Exception
                result.DimsFail += 1
                Log("[DIMCORE][DIM][" & axis & "][FAIL] method=" & method & " message=" & OneLine(ex.Message))
            End Try
        End Sub

        Private Function MoveDimensionExterior(draftDoc As DraftDocument, dimObj As Dimension, placement As DimCorePlacementResult, vc As DimCoreViewCandidate, axis As String) As Boolean
            Dim method As String = "TrackDistance"
            Dim tracks As Double() = {placement.PreferredTrackDistance, placement.AlternateTrackDistance}
            For i As Integer = 0 To tracks.Length - 1
                Dim td = tracks(i)
                Log("[DIMCORE][MOVE][" & axis & "][TRY] method=" & method & " trackDistance=" & Fmt(td) & " x=" & Fmt(placement.X) & " y=" & Fmt(placement.Y))
                Try
                    dimObj.TrackDistance = td

                    Dim outside As Boolean = VerifyActualDimensionOutsideBBox(dimObj, placement, vc, axis)
                    Log("[DIMCORE][MOVE][" & axis & "][OK] method=" & method & " x=" & Fmt(placement.X) & " y=" & Fmt(placement.Y))
                    If outside Then Return True

                    If i = 0 Then
                        Log("[DIMCORE][MOVE][" & axis & "][FAIL] method=" & method & " message=preferred_track_not_outside_bbox_retrying_opposite_sign")
                    End If
                Catch ex As Exception
                    Log("[DIMCORE][MOVE][" & axis & "][FAIL] method=" & method & " message=" & OneLine(ex.Message))
                End Try
            Next
            Return False
        End Function

        Private Sub TryCenterDimensionText(dimObj As Dimension, axis As String)
            If dimObj Is Nothing Then Return
            Try : CallByName(dimObj, "CoordinateTextPosition", CallType.Let, 1) : Catch : End Try
            Try : CallByName(dimObj, "TextPosition", CallType.Let, 1) : Catch : End Try
            Try : CallByName(dimObj, "SetTextOffsets", CallType.Method, 0.0R, 0.0R) : Catch : End Try
            Log("[DIMCORE][TEXT][" & axis & "][CENTER] method=TextPosition/SetTextOffsets")
        End Sub

        Private Function VerifyActualDimensionOutsideBBox(dimObj As Dimension, placement As DimCorePlacementResult, vc As DimCoreViewCandidate, axis As String) As Boolean
            Dim desiredOutside As Boolean = IsPlacementOutsideBBox(axis, placement.Side, placement.X, placement.Y, vc.View)
            Dim desiredDistance As Double = PlacementDistanceOutsideBBox(axis, placement.Side, placement.X, placement.Y, vc.View)
            Log("[DIMCORE][VERIFY][PLACE][" & axis & "] side=" & placement.Side & " outside=" & desiredOutside.ToString() & " distance=" & Fmt(desiredDistance))

            Dim rx1 As Double = 0.0R, ry1 As Double = 0.0R, rx2 As Double = 0.0R, ry2 As Double = 0.0R
            If TryReadDimensionRange(dimObj, rx1, ry1, rx2, ry2) Then
                Dim minX = Math.Min(rx1, rx2)
                Dim maxX = Math.Max(rx1, rx2)
                Dim minY = Math.Min(ry1, ry2)
                Dim maxY = Math.Max(ry1, ry2)
                Dim centerX = (minX + maxX) / 2.0R
                Dim centerY = (minY + maxY) / 2.0R
                Dim rangeOutside = IsPlacementOutsideBBox(axis, placement.Side, centerX, centerY, vc.View)
                Dim rangeDistance = PlacementDistanceOutsideBBox(axis, placement.Side, centerX, centerY, vc.View)
                Log("[DIMCORE][VERIFY][PLACE][" & axis & "][RANGE] minX=" & Fmt(minX) & " minY=" & Fmt(minY) &
                    " maxX=" & Fmt(maxX) & " maxY=" & Fmt(maxY) &
                    " centerX=" & Fmt(centerX) & " centerY=" & Fmt(centerY) &
                    " outside=" & rangeOutside.ToString() & " distance=" & Fmt(rangeDistance))
                Return desiredOutside AndAlso rangeOutside
            End If

            Log("[DIMCORE][VERIFY][PLACE][" & axis & "][RANGE] unreadable=True")
            Return desiredOutside
        End Function

        Private Shared Function TryReadDimensionRange(d As Dimension, ByRef x1 As Double, ByRef y1 As Double, ByRef x2 As Double, ByRef y2 As Double) As Boolean
            x1 = 0.0R : y1 = 0.0R : x2 = 0.0R : y2 = 0.0R
            Try
                d.Range(x1, y1, x2, y2)
                Return True
            Catch
                Return False
            End Try
        End Function

        Private Sub LogExistingDimensions(sheet As Sheet)
            Dim n As Integer = 0
            Try
                If sheet IsNot Nothing AndAlso sheet.Dimensions IsNot Nothing Then n = CInt(sheet.Dimensions.Count)
            Catch
                n = -1
            End Try
            Log("[DIMCORE][EXISTING_DIMS] count=" & n.ToString(CultureInfo.InvariantCulture))
            Log("[DIMCORE][CLEANUP][SKIP] reason=no_safe_dim_identification")
        End Sub

        Private Sub LogUsableArea(sheetArea As BoundingBox2D)
            If sheetArea Is Nothing Then
                Log("[DIMCORE][USABLE_AREA] minX=0 minY=0 maxX=0 maxY=0 source=none")
                Return
            End If
            Log("[DIMCORE][USABLE_AREA] minX=" & Fmt(sheetArea.MinX) &
                " minY=" & Fmt(sheetArea.MinY) &
                " maxX=" & Fmt(sheetArea.MaxX) &
                " maxY=" & Fmt(sheetArea.MaxY) &
                " source=currentSheet")
        End Sub

        Private Shared Function IsInsideUsable(x As Double, y As Double, sheetArea As BoundingBox2D) As Boolean
            If sheetArea Is Nothing Then Return x >= 0.0R AndAlso y >= 0.0R
            Return x >= sheetArea.MinX AndAlso x <= sheetArea.MaxX AndAlso y >= sheetArea.MinY AndAlso y <= sheetArea.MaxY
        End Function

        Private Shared Function IsPlacementOutsideBBox(axis As String, side As String, x As Double, y As Double, v As DVGeom2ViewInfo) As Boolean
            If v Is Nothing OrElse Not v.SheetMinX.HasValue OrElse Not v.SheetMaxX.HasValue OrElse Not v.SheetMinY.HasValue OrElse Not v.SheetMaxY.HasValue Then Return False
            If String.Equals(axis, "H", StringComparison.OrdinalIgnoreCase) Then
                If String.Equals(side, "top", StringComparison.OrdinalIgnoreCase) Then Return y > v.SheetMaxY.Value + Tol
                If String.Equals(side, "bottom", StringComparison.OrdinalIgnoreCase) Then Return y < v.SheetMinY.Value - Tol
            Else
                If String.Equals(side, "left", StringComparison.OrdinalIgnoreCase) Then Return x < v.SheetMinX.Value - Tol
                If String.Equals(side, "right", StringComparison.OrdinalIgnoreCase) Then Return x > v.SheetMaxX.Value + Tol
            End If
            Return False
        End Function

        Private Shared Function PlacementDistanceOutsideBBox(axis As String, side As String, x As Double, y As Double, v As DVGeom2ViewInfo) As Double
            If v Is Nothing OrElse Not v.SheetMinX.HasValue OrElse Not v.SheetMaxX.HasValue OrElse Not v.SheetMinY.HasValue OrElse Not v.SheetMaxY.HasValue Then Return 0.0R
            If String.Equals(axis, "H", StringComparison.OrdinalIgnoreCase) Then
                If String.Equals(side, "top", StringComparison.OrdinalIgnoreCase) Then Return y - v.SheetMaxY.Value
                If String.Equals(side, "bottom", StringComparison.OrdinalIgnoreCase) Then Return v.SheetMinY.Value - y
            Else
                If String.Equals(side, "left", StringComparison.OrdinalIgnoreCase) Then Return v.SheetMinX.Value - x
                If String.Equals(side, "right", StringComparison.OrdinalIgnoreCase) Then Return x - v.SheetMaxX.Value
            End If
            Return 0.0R
        End Function

        Private Sub Finish(result As DimCoreResult)
            Log("[DIMCORE][SUMMARY] viewsEvaluated=" & result.ViewsEvaluated.ToString(CultureInfo.InvariantCulture) &
                " viewsAccepted=" & result.ViewsAccepted.ToString(CultureInfo.InvariantCulture) &
                " dimsTried=" & result.DimsTried.ToString(CultureInfo.InvariantCulture) &
                " dimsOk=" & result.DimsOk.ToString(CultureInfo.InvariantCulture) &
                " dimsFail=" & result.DimsFail.ToString(CultureInfo.InvariantCulture) &
                " valuesOk=" & result.ValuesOk.ToString(CultureInfo.InvariantCulture) &
                " placementsOk=" & result.PlacementsOk.ToString(CultureInfo.InvariantCulture) &
                " placementsFail=" & result.PlacementsFail.ToString(CultureInfo.InvariantCulture))
            Log("[DIMCORE][RESULT] " & If(result.Success, "OK", "FAIL") & " reason=" & result.Reason)
            Log("[DIMCORE][END]")
        End Sub

        Private Shared Function ReadDimensionValue(d As Dimension) As Double
            Try : Return CDbl(d.Value) : Catch : Return Double.NaN : End Try
        End Function

        Private Shared Function ReadDimensionStatus(d As Dimension) As String
            Try : Return Convert.ToString(d.StatusOfDimension, CultureInfo.InvariantCulture) : Catch : Return "" : End Try
        End Function

        Private Sub Log(message As String)
            Try
                If _log IsNot Nothing Then _log(message)
            Catch
            End Try
        End Sub

        Private Shared Function Fmt(v As Double) As String
            If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then Return "NaN"
            Return v.ToString("0.############", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function OneLine(value As String) As String
            Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
        End Function
    End Class
End Namespace
