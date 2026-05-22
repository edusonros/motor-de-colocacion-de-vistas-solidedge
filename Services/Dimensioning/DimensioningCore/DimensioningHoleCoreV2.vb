Option Strict Off

Imports System.Globalization
Imports System.Linq
Imports Extraer_dft_dxf_flatdxf.DimensioningLab
Imports SolidEdgeDraft
Imports SolidEdgeFrameworkSupport

Namespace DimensioningCore
    Public NotInheritable Class DimensioningHoleCoreV2
        Private Const MinReferenceLineLengthRaw As Double = 0.05R
        Private Const ValueTolerance As Double = 0.0005R
        Private Const LocalOffset As Double = 0.008R
        Private Const SpacingBetweenHoleDims As Double = 0.006R
        Private Const ExteriorOffsetBase As Double = 0.02R
        Private ReadOnly _log As Action(Of String)

        Public Sub New(Optional log As Action(Of String) = Nothing)
            _log = log
        End Sub

        Public Function Run(draftDoc As DraftDocument,
                            lineSnapshot As DVGeom2Snapshot,
                            circleSnapshot As DVGeom2CircleSnapshot,
                            mode As DimHoleMode) As DimHoleResult
            Dim result As New DimHoleResult()
            Log("[DIMHOLE][ENTER]")
            Log("[DIMHOLE][MODE] mode=" & mode.ToString())
            Log("[DIMHOLE][DOC] path=" & If(lineSnapshot Is Nothing, "", lineSnapshot.DftPath))

            If lineSnapshot Is Nothing OrElse circleSnapshot Is Nothing Then
                result.Success = False
                result.Reason = "missing_dvgeom2_source"
                Finish(result)
                Return result
            End If

            Dim viewInfo = SelectCurrentView(lineSnapshot)
            If viewInfo Is Nothing Then
                result.Success = False
                result.Reason = "no_current_dimcore_view"
                Finish(result)
                Return result
            End If

            Log("[DIMHOLE][VIEW][SELECT] view=" & viewInfo.ViewName & " reason=current_dimcore_view")
            Log("[DIMHOLE][VIEW][DATA] lines=" & viewInfo.TotalLines.ToString(CultureInfo.InvariantCulture) &
                " circles=" & circleSnapshot.TotalCircles.ToString(CultureInfo.InvariantCulture))
            Dim viewLines = lineSnapshot.Lines.Where(Function(l) l IsNot Nothing AndAlso l.Usable AndAlso
                                                            String.Equals(l.ViewName, viewInfo.ViewName, StringComparison.OrdinalIgnoreCase) AndAlso
                                                            String.Equals(l.SheetName, viewInfo.SheetName, StringComparison.OrdinalIgnoreCase)).ToList()
            Dim usableCircles = circleSnapshot.Circles.Where(Function(c) c IsNot Nothing AndAlso c.Usable).ToList()
            result.Circles = circleSnapshot.TotalCircles
            Log("[DIMHOLE][SOURCE][LINES] total=" & viewInfo.TotalLines.ToString(CultureInfo.InvariantCulture) &
                " usable=" & viewLines.Count.ToString(CultureInfo.InvariantCulture))
            Log("[DIMHOLE][SOURCE][CIRCLES] total=" & circleSnapshot.TotalCircles.ToString(CultureInfo.InvariantCulture) &
                " usable=" & usableCircles.Count.ToString(CultureInfo.InvariantCulture))

            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            Dim dims As Dimensions = Nothing
            If mode <> DimHoleMode.Preview Then
                Try
                    Try : sheet.Activate() : Catch : End Try
                    dims = CType(sheet.Dimensions, Dimensions)
                Catch ex As Exception
                    result.Success = False
                    result.Reason = "sheet_dimensions_unavailable"
                    Log("[DIMHOLE][ERROR] member=Sheet.Dimensions message=" & OneLine(ex.Message))
                    Finish(result)
                    Return result
                End Try
            End If
            LogExistingDimensions(sheet)

            Dim toProcess = usableCircles
            If mode = DimHoleMode.TestOneCircle Then toProcess = usableCircles.Take(1).ToList()

            For Each circle As DVGeom2CircleInfo In toProcess
                result.Processed += 1
                Log("[DIMHOLE][CIRCLE] idx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " centerRaw=(" & Fmt(circle.RawCenterX) & ";" & Fmt(circle.RawCenterY) & ")" &
                    " centerSheet=(" & Fmt(circle.SheetCenterX) & ";" & Fmt(circle.SheetCenterY) & ")" &
                    " diameterRaw=" & Fmt(circle.RawDiameter))

                Dim refs = SelectReferences(circle, viewLines)
                If refs Is Nothing OrElse refs.VerticalLine Is Nothing OrElse refs.HorizontalLine Is Nothing Then
                    result.Fail += 1
                    Log("[DIMHOLE][CIRCLE][SKIP] idx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " reason=no_reference_lines")
                    Continue For
                End If

                Log("[DIMHOLE][REF][V][SELECT] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineIdx=" & refs.VerticalLine.LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " distanceRaw=" & Fmt(refs.ExpectedX) & " expected=" & Fmt(refs.ExpectedX) & " reason=nearest_vertical")
                Log("[DIMHOLE][REF][H][SELECT] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineIdx=" & refs.HorizontalLine.LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " distanceRaw=" & Fmt(refs.ExpectedY) & " expected=" & Fmt(refs.ExpectedY) & " reason=nearest_horizontal")

                Log("[DIMHOLE][PLACE][X] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " x=" & Fmt(circle.SheetCenterX) &
                    " y=" & Fmt(viewInfo.SheetMaxY.Value + ExteriorOffsetBase + circle.CircleIndex * SpacingBetweenHoleDims) &
                    " strategy=exterior")
                Log("[DIMHOLE][PLACE][Y] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " x=" & Fmt(viewInfo.SheetMinX.Value - ExteriorOffsetBase - circle.CircleIndex * SpacingBetweenHoleDims) &
                    " y=" & Fmt(circle.SheetCenterY) &
                    " strategy=exterior")

                If mode = DimHoleMode.Preview Then Continue For

                If TryCreateDiameter(dims, circle, result) Then result.DiamOk += 1 Else result.Fail += 1
                If TryCreatePosX(dims, circle, refs, result) Then result.PosXOk += 1 Else result.Fail += 1
                If TryCreatePosY(dims, circle, refs, result) Then result.PosYOk += 1 Else result.Fail += 1
                If mode = DimHoleMode.TestOneCircle Then Exit For
            Next

            Log("[DIMHOLE][CREATED_DIMS] diameter=" & result.DiamOk.ToString(CultureInfo.InvariantCulture) &
                " posX=" & result.PosXOk.ToString(CultureInfo.InvariantCulture) &
                " posY=" & result.PosYOk.ToString(CultureInfo.InvariantCulture))
            LogFinalDimensions(sheet)

            If mode = DimHoleMode.Preview Then
                result.Success = usableCircles.Count > 0
                result.Reason = If(result.Success, "preview_completed", "no_usable_circles")
            ElseIf result.DiamOk > 0 AndAlso result.PosXOk > 0 AndAlso result.PosYOk > 0 Then
                result.Success = True
                result.Reason = "first_hole_dimensioned"
            ElseIf usableCircles.Count > 0 Then
                result.Success = False
                result.Reason = "geometry_ok_dimension_method_failed"
            Else
                result.Success = False
                result.Reason = "no_usable_circles"
            End If
            Finish(result)
            Return result
        End Function

        Private Function SelectCurrentView(snapshot As DVGeom2Snapshot) As DVGeom2ViewInfo
            If snapshot Is Nothing Then Return Nothing
            Return snapshot.Views.
                Where(Function(v) v IsNot Nothing AndAlso v.UsableLines > 0 AndAlso v.HorizontalLines > 0 AndAlso v.VerticalLines > 0 AndAlso v.SheetMinX.HasValue AndAlso v.SheetMaxX.HasValue AndAlso v.SheetMinY.HasValue AndAlso v.SheetMaxY.HasValue AndAlso (CDbl(v.InclinedLines) / CDbl(Math.Max(1, v.TotalLines))) <= 0.2R).
                FirstOrDefault()
        End Function

        Private Function SelectReferences(circle As DVGeom2CircleInfo, lines As List(Of DVGeom2LineInfo)) As DimHoleReferenceSelection
            Dim verticals = lines.Where(Function(l) String.Equals(l.Orientation, "vertical", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()
            Dim horizontals = lines.Where(Function(l) String.Equals(l.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()
            Dim bestV As DVGeom2LineInfo = Nothing
            Dim bestVD As Double = Double.MaxValue
            For Each l In verticals
                Dim lineX = (l.RawStartX + l.RawEndX) / 2.0R
                Dim d = Math.Abs(circle.RawCenterX - lineX)
                Log("[DIMHOLE][REF][V][CANDIDATE] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineIdx=" & l.LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineX=" & Fmt(lineX) & " centerX=" & Fmt(circle.RawCenterX) & " distance=" & Fmt(d))
                If d < bestVD Then bestVD = d : bestV = l
            Next

            Dim bestH As DVGeom2LineInfo = Nothing
            Dim bestHD As Double = Double.MaxValue
            For Each l In horizontals
                Dim lineY = (l.RawStartY + l.RawEndY) / 2.0R
                Dim d = Math.Abs(circle.RawCenterY - lineY)
                Log("[DIMHOLE][REF][H][CANDIDATE] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineIdx=" & l.LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " lineY=" & Fmt(lineY) & " centerY=" & Fmt(circle.RawCenterY) & " distance=" & Fmt(d))
                If d < bestHD Then bestHD = d : bestH = l
            Next

            Return New DimHoleReferenceSelection With {.VerticalLine = bestV, .HorizontalLine = bestH, .ExpectedX = bestVD, .ExpectedY = bestHD}
        End Function

        Private Function TryCreateDiameter(dims As Dimensions, circle As DVGeom2CircleInfo, result As DimHoleResult) As Boolean
            Log("[DIMHOLE][DIAM][TRY] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " method=AddCircularDiameter")
            Try
                Dim obj As Object = circle.SourceCircleObject
                Try : obj = CallByName(obj, "Reference", CallType.Get) : Catch : End Try
                Dim d As Dimension = dims.AddCircularDiameter(obj)
                Dim value = ReadDimensionValue(d)
                Dim diff = Math.Abs(value - circle.RawDiameter)
                Dim ok = diff <= ValueTolerance
                Log("[DIMHOLE][DIAM][OK] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " value=" & Fmt(value) & " expected=" & Fmt(circle.RawDiameter) & " diff=" & Fmt(diff))
                Log("[DIMHOLE][VERIFY][DIAM] value=" & Fmt(value) & " expected=" & Fmt(circle.RawDiameter) & " diff=" & Fmt(diff) & " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMHOLE][DIAM][FAIL] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreatePosX(dims As Dimensions, circle As DVGeom2CircleInfo, refs As DimHoleReferenceSelection, result As DimHoleResult) As Boolean
            Log("[DIMHOLE][POSX][TRY] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " method=AddDistanceBetweenObjects")
            Try
                Dim d As Dimension = dims.AddDistanceBetweenObjects(refs.VerticalLine.SourceLineObject, refs.VerticalLine.RawStartX, circle.RawCenterY, 0.0R, False, circle.SourceCircleObject, circle.RawCenterX, circle.RawCenterY, 0.0R, True)
                Dim value = ReadDimensionValue(d)
                Dim diff = Math.Abs(value - refs.ExpectedX)
                Dim ok = diff <= ValueTolerance
                Log("[DIMHOLE][POSX][OK] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " value=" & Fmt(value) & " expected=" & Fmt(refs.ExpectedX) & " diff=" & Fmt(diff))
                Log("[DIMHOLE][VERIFY][POSX] value=" & Fmt(value) & " expected=" & Fmt(refs.ExpectedX) & " diff=" & Fmt(diff) & " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMHOLE][POSX][FAIL] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreatePosY(dims As Dimensions, circle As DVGeom2CircleInfo, refs As DimHoleReferenceSelection, result As DimHoleResult) As Boolean
            Log("[DIMHOLE][POSY][TRY] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " method=AddDistanceBetweenObjects")
            Try
                Dim d As Dimension = dims.AddDistanceBetweenObjects(refs.HorizontalLine.SourceLineObject, circle.RawCenterX, refs.HorizontalLine.RawStartY, 0.0R, False, circle.SourceCircleObject, circle.RawCenterX, circle.RawCenterY, 0.0R, True)
                Dim value = ReadDimensionValue(d)
                Dim diff = Math.Abs(value - refs.ExpectedY)
                Dim ok = diff <= ValueTolerance
                Log("[DIMHOLE][POSY][OK] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " value=" & Fmt(value) & " expected=" & Fmt(refs.ExpectedY) & " diff=" & Fmt(diff))
                Log("[DIMHOLE][VERIFY][POSY] value=" & Fmt(value) & " expected=" & Fmt(refs.ExpectedY) & " diff=" & Fmt(diff) & " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMHOLE][POSY][FAIL] circleIdx=" & circle.CircleIndex.ToString(CultureInfo.InvariantCulture) & " message=" & OneLine(ex.Message))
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
            Log("[DIMHOLE][EXISTING_DIMS] count=" & n.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub LogFinalDimensions(sheet As Sheet)
            Dim n As Integer = 0
            Try
                If sheet IsNot Nothing AndAlso sheet.Dimensions IsNot Nothing Then n = CInt(sheet.Dimensions.Count)
            Catch
                n = -1
            End Try
            Log("[DIMHOLE][FINAL_DIMS] count=" & n.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub Finish(result As DimHoleResult)
            Log("[DIMHOLE][SUMMARY] circles=" & result.Circles.ToString(CultureInfo.InvariantCulture) &
                " processed=" & result.Processed.ToString(CultureInfo.InvariantCulture) &
                " diamOk=" & result.DiamOk.ToString(CultureInfo.InvariantCulture) &
                " posXOk=" & result.PosXOk.ToString(CultureInfo.InvariantCulture) &
                " posYOk=" & result.PosYOk.ToString(CultureInfo.InvariantCulture) &
                " fail=" & result.Fail.ToString(CultureInfo.InvariantCulture))
            Dim status = If(result.Success, "OK", If(result.Processed > 0, "PARTIAL", "FAIL"))
            Log("[DIMHOLE][RESULT] " & status & " reason=" & result.Reason)
            Log("[DIMHOLE][END]")
        End Sub

        Private Shared Function ReadDimensionValue(d As Dimension) As Double
            Try : Return CDbl(d.Value) : Catch : Return Double.NaN : End Try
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
