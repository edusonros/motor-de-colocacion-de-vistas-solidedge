Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports Extraer_dft_dxf_flatdxf.DimensioningLab
Imports SolidEdgeDraft
Imports SolidEdgeFrameworkSupport

Namespace DimensioningCore
    Public NotInheritable Class DimensioningHolePatternCoreV21
        Private Const GroupTolerance As Double = 0.0005R
        Private Const MinReferenceLineLengthRaw As Double = 0.05R
        Private Const ValueTolerance As Double = 0.0005R
        Private Const ChainOffsetSheet As Double = 0.012R
        Private Const YDimOffsetSheet As Double = 0.018R
        Private Const ApplyPatternDimensions As Boolean = True
        Private Const EnableDimInitDataProbe As Boolean = False
        Private Const PreferredPatternDimensionStyleName As String = "U2,5"
        Private Const PreferredPatternDimensionColorSourceStyleName As String = "U3,5"
        Private Const PreferredPatternDimensionColor As Integer = 16711680 ' RGB(0, 0, 255) as COLORREF
        Private ReadOnly _log As Action(Of String)
        Private _probeLog As StringBuilder
        Private _createLog As StringBuilder
        Private _patternDimensionStyle As Object
        Private _patternDimensionColorSourceStyle As Object

        Public Sub New(Optional log As Action(Of String) = Nothing)
            _log = log
        End Sub

        Public Function Run(draftDoc As DraftDocument,
                            lineSnapshot As DVGeom2Snapshot,
                            circleSnapshot As DVGeom2CircleSnapshot,
                            mode As DimPatternMode) As DimPatternResult
            Dim result As New DimPatternResult()
            Log("[DIMPATTERN][ENTER]")
            Log("[DIMPATTERN][MODE] mode=" & mode.ToString())
            Log("[DIMPATTERN][DOC] path=" & If(lineSnapshot Is Nothing, "", lineSnapshot.DftPath))

            If lineSnapshot Is Nothing OrElse circleSnapshot Is Nothing Then
                result.Success = False
                result.Reason = "missing_dvgeom2_source"
                Finish(result)
                Return result
            End If

            Dim viewInfo = SelectCurrentView(lineSnapshot, circleSnapshot)
            If viewInfo Is Nothing Then
                result.Success = False
                result.Reason = "current_view_not_found"
                Finish(result)
                Return result
            End If

            Log("[DIMPATTERN][VIEW][SELECT] view=" & viewInfo.ViewName)
            Dim lines = lineSnapshot.Lines.Where(Function(l) l IsNot Nothing AndAlso l.Usable AndAlso
                                                        String.Equals(l.ViewName, viewInfo.ViewName, StringComparison.OrdinalIgnoreCase) AndAlso
                                                        String.Equals(l.SheetName, viewInfo.SheetName, StringComparison.OrdinalIgnoreCase)).ToList()
            Dim circles = circleSnapshot.Circles.Where(Function(c) c IsNot Nothing AndAlso c.Usable).ToList()
            Dim plan = BuildPatternPlan(viewInfo, lines, circles, lineSnapshot.LogsFolder)
            result.Plan = plan
            result.PlanArtifactPath = If(plan Is Nothing, "", plan.PlanArtifactPath)
            result.Symmetric = plan IsNot Nothing AndAlso plan.Symmetry.Mode <> HolePatternSymmetryMode.None

            If mode = DimPatternMode.PreviewPatternPlan OrElse mode = DimPatternMode.PreviewSymmetryPattern Then
                result.Success = plan IsNot Nothing
                result.Reason = If(result.Success, "pattern_plan_built", "pattern_plan_failed")
                Finish(result)
                Return result
            End If

            If mode = DimPatternMode.ProbeCreateOneDistance Then
                ProbePatternDistanceCreation(draftDoc, viewInfo, plan, result)
                result.Success = False
                result.Reason = "probe_completed_no_persistent_dimensions"
                Finish(result)
                Return result
            End If

            If mode = DimPatternMode.ProbeCenterAnchorCreation Then
                ProbeCenterAnchorCreation(draftDoc, viewInfo, plan, result)
                result.Success = False
                result.Reason = "center_anchor_probe_completed_no_persistent_dimensions"
                Finish(result)
                Return result
            End If

            If mode = DimPatternMode.TestPatternCurrentView OrElse mode = DimPatternMode.TestCreatePatternCurrentView OrElse mode = DimPatternMode.ApplyPatternCurrentView Then
                _createLog = New StringBuilder()
                Log("[DIMPATTERN][CREATE][ARTIFACT][ENTER]")
                CreatePatternFromPlan(draftDoc, viewInfo, plan, result)
            End If

            If result.ChainOk >= plan.ChainDimensionCount AndAlso result.YOk AndAlso result.FailedCount = 0 Then
                result.Success = True
                result.Reason = "pattern_current_view_created"
            ElseIf result.ChainOk = 0 AndAlso Not result.YOk Then
                result.Success = False
                result.Reason = "no_pattern_dimensions_created"
            ElseIf result.ChainOk > 0 OrElse result.YOk Then
                result.Success = False
                result.Reason = "some_pattern_items_failed"
            Else
                result.Success = False
                result.Reason = If(plan Is Nothing, "pattern_plan_missing", "pattern_geometry_ok_dimension_method_incomplete")
            End If
            Finish(result)
            Return result
        End Function

        Private Function BuildPatternPlan(viewInfo As DVGeom2ViewInfo,
                                          lines As List(Of DVGeom2LineInfo),
                                          circles As List(Of DVGeom2CircleInfo),
                                          logsFolder As String) As HolePatternDimensionPlan
            Log("[DIMPATTERN][PLAN][ENTER]")
            Log("[DIMPATTERN][PLAN][VIEW] view=" & If(viewInfo Is Nothing, "", viewInfo.ViewName))
            Dim plan As New HolePatternDimensionPlan()
            If viewInfo Is Nothing Then Return plan
            plan.ViewName = viewInfo.ViewName
            plan.HoleCount = If(circles Is Nothing, 0, circles.Count)
            Log("[DIMPATTERN][PLAN][HOLES] count=" & plan.HoleCount.ToString(CultureInfo.InvariantCulture))

            If circles Is Nothing OrElse circles.Count = 0 Then
                plan.PatternType = HolePatternType.NoHoles
                plan.FallbackMode = "preview_only"
                plan.Warnings.Add("no_usable_holes")
                Log("[DIMPATTERN][TYPE][RESULT] type=NoHoles reason=no_usable_holes")
                WritePlanArtifact(plan, logsFolder)
                Return plan
            End If

            BuildHoleGroups(plan, circles)
            DetectSymmetry(plan)
            plan.PatternType = DetectPatternType(plan)
            Log("[DIMPATTERN][TYPE][RESULT] type=" & plan.PatternType.ToString() & " reason=" & PatternReason(plan))
            BuildReferenceSet(plan, lines)
            BuildPlannedItems(plan, viewInfo)
            ResolvePlanSheetCoordinates(plan, viewInfo)
            ValidatePlannedGeometry(plan, viewInfo)
            WritePlanArtifact(plan, logsFolder)
            Log("[DIMPATTERN][PLAN][RESULT] type=" & plan.PatternType.ToString() &
                " dims=" & plan.PlannedDimensions.Count.ToString(CultureInfo.InvariantCulture) &
                " diamDims=" & plan.PlannedDiameterDimensions.Count.ToString(CultureInfo.InvariantCulture) &
                " notes=" & plan.PlannedAnnotations.Count.ToString(CultureInfo.InvariantCulture) &
                " centerlines=" & plan.PlannedCenterlines.Count.ToString(CultureInfo.InvariantCulture))
            Return plan
        End Function

        Private Sub BuildHoleGroups(plan As HolePatternDimensionPlan, circles As List(Of DVGeom2CircleInfo))
            Dim diameterValues = GroupByValue(circles.Select(Function(c) c.RawDiameter).ToList(), 0.0002R)
            Dim xValues = GroupByValue(circles.Select(Function(c) c.RawCenterX).ToList(), GroupTolerance).OrderBy(Function(v) v).ToList()
            Dim yValues = GroupByValue(circles.Select(Function(c) c.RawCenterY).ToList(), GroupTolerance).OrderByDescending(Function(v) v).ToList()
            Log("[DIMPATTERN][GROUP][DIAM] groups=" & diameterValues.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(diameterValues))
            Log("[DIMPATTERN][GROUP][X] count=" & xValues.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(xValues))
            Log("[DIMPATTERN][GROUP][Y] count=" & yValues.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(yValues))

            For i As Integer = 0 To diameterValues.Count - 1
                plan.DiameterGroups.Add(New HoleDiameterGroup With {.GroupId = i + 1, .RawDiameter = diameterValues(i)})
            Next
            For i As Integer = 0 To xValues.Count - 1
                plan.Columns.Add(New HoleColumn With {.ColumnId = i + 1, .RawX = xValues(i)})
            Next
            For i As Integer = 0 To yValues.Count - 1
                plan.Rows.Add(New HoleRow With {.RowId = i + 1, .RawY = yValues(i)})
            Next

            For Each c In circles
                Dim h As New HoleInfo With {
                    .CircleIndex = c.CircleIndex,
                    .RawCenterX = c.RawCenterX,
                    .RawCenterY = c.RawCenterY,
                    .SheetCenterX = c.SheetCenterX,
                    .SheetCenterY = c.SheetCenterY,
                    .RawDiameter = c.RawDiameter,
                    .DiameterGroupId = FindNearestIndex(diameterValues, c.RawDiameter, 0.0002R) + 1,
                    .ColumnId = FindNearestIndex(xValues, c.RawCenterX, GroupTolerance) + 1,
                    .RowId = FindNearestIndex(yValues, c.RawCenterY, GroupTolerance) + 1,
                    .SourceCircle = c
                }
                plan.Holes.Add(h)
                Dim dg = plan.DiameterGroups.FirstOrDefault(Function(g) g.GroupId = h.DiameterGroupId)
                If dg IsNot Nothing Then dg.Holes.Add(h)
                Dim row = plan.Rows.FirstOrDefault(Function(r) r.RowId = h.RowId)
                If row IsNot Nothing Then row.HolesSortedByX.Add(h)
                Dim col = plan.Columns.FirstOrDefault(Function(k) k.ColumnId = h.ColumnId)
                If col IsNot Nothing Then col.HolesSortedByY.Add(h)
            Next

            For Each row In plan.Rows
                row.HolesSortedByX = row.HolesSortedByX.OrderBy(Function(h) h.RawCenterX).ToList()
                Log("[DIMPATTERN][ROW] id=" & row.RowId.ToString(CultureInfo.InvariantCulture) & " y=" & Fmt(row.RawY) & " holes=" & String.Join(",", row.HolesSortedByX.Select(Function(h) h.CircleIndex.ToString(CultureInfo.InvariantCulture)).ToArray()))
            Next
            For Each col In plan.Columns
                col.HolesSortedByY = col.HolesSortedByY.OrderByDescending(Function(h) h.RawCenterY).ToList()
                Log("[DIMPATTERN][COL] id=" & col.ColumnId.ToString(CultureInfo.InvariantCulture) & " x=" & Fmt(col.RawX) & " holes=" & String.Join(",", col.HolesSortedByY.Select(Function(h) h.CircleIndex.ToString(CultureInfo.InvariantCulture)).ToArray()))
            Next
        End Sub

        Private Sub DetectSymmetry(plan As HolePatternDimensionPlan)
            Dim hOk = False
            Dim vOk = False
            Dim axisY As Double = 0.0R
            Dim axisX As Double = 0.0R
            If plan.Rows.Count > 1 Then
                axisY = (plan.Rows.Max(Function(r) r.RawY) + plan.Rows.Min(Function(r) r.RawY)) / 2.0R
                hOk = AreValuesSymmetric(plan.Rows.Select(Function(r) r.RawY).ToList(), axisY, GroupTolerance)
            End If
            If plan.Columns.Count > 1 Then
                axisX = (plan.Columns.Max(Function(c) c.RawX) + plan.Columns.Min(Function(c) c.RawX)) / 2.0R
                vOk = AreValuesSymmetric(plan.Columns.Select(Function(c) c.RawX).ToList(), axisX, GroupTolerance)
            End If
            plan.Symmetry.HorizontalOk = hOk
            plan.Symmetry.VerticalOk = vOk
            plan.Symmetry.AxisY = axisY
            plan.Symmetry.AxisX = axisX
            plan.Symmetry.Mode = If(hOk AndAlso vOk, HolePatternSymmetryMode.Both, If(hOk, HolePatternSymmetryMode.Horizontal, If(vOk, HolePatternSymmetryMode.Vertical, HolePatternSymmetryMode.None)))
            plan.Symmetry.Reason = If(plan.Symmetry.Mode = HolePatternSymmetryMode.None, "no_symmetric_row_or_column_pairs", "symmetric_groups")
            Log("[DIMPATTERN][SYMM][H] ok=" & hOk.ToString() & " axisY=" & Fmt(axisY) & " reason=" & If(hOk, "row_pairs_match", "row_pairs_missing_or_unbalanced"))
            Log("[DIMPATTERN][SYMM][V] ok=" & vOk.ToString() & " axisX=" & Fmt(axisX) & " reason=" & If(vOk, "column_pairs_match", "column_pairs_missing_or_unbalanced"))
            Log("[DIMPATTERN][SYMM][RESULT] mode=" & plan.Symmetry.Mode.ToString())
        End Sub

        Private Function DetectPatternType(plan As HolePatternDimensionPlan) As HolePatternType
            Log("[DIMPATTERN][TYPE][EVAL]")
            If plan.HoleCount <= 0 Then Return HolePatternType.NoHoles
            If plan.HoleCount = 1 Then Return HolePatternType.SingleHole
            If plan.Rows.Count = 1 Then Return HolePatternType.SingleRow
            If plan.Columns.Count = 1 Then Return HolePatternType.SingleColumn
            Dim rectangular = IsRectangularGrid(plan)
            If rectangular AndAlso plan.DiameterGroups.Count > 1 Then Return HolePatternType.MultipleDiameterGrid
            If rectangular AndAlso plan.Rows.Count = 2 AndAlso plan.Symmetry.HorizontalOk AndAlso RowsShareColumns(plan) Then Return HolePatternType.SymmetricTwoRows
            If rectangular AndAlso plan.Rows.Count > 2 AndAlso plan.Symmetry.HorizontalOk Then Return HolePatternType.SymmetricMultiRows
            If rectangular Then Return HolePatternType.RectangularGrid
            If plan.DiameterGroups.Count > 1 Then Return HolePatternType.MixedPattern
            Return HolePatternType.IrregularPattern
        End Function

        Private Function PatternReason(plan As HolePatternDimensionPlan) As String
            Select Case plan.PatternType
                Case HolePatternType.NoHoles : Return "no_usable_holes"
                Case HolePatternType.SingleHole : Return "one_hole"
                Case HolePatternType.SingleRow : Return "one_row_multiple_columns"
                Case HolePatternType.SingleColumn : Return "one_column_multiple_rows"
                Case HolePatternType.RectangularGrid : Return "rows_share_columns"
                Case HolePatternType.SymmetricTwoRows : Return "two_rows_symmetric_same_columns"
                Case HolePatternType.SymmetricMultiRows : Return "multiple_rows_symmetric_same_columns"
                Case HolePatternType.MultipleDiameterGrid : Return "rectangular_grid_multiple_diameters"
                Case HolePatternType.MixedPattern : Return "non_rectangular_multiple_diameters"
                Case Else : Return "not_a_clear_grid"
            End Select
        End Function

        Private Sub BuildReferenceSet(plan As HolePatternDimensionPlan, lines As List(Of DVGeom2LineInfo))
            If lines Is Nothing Then Return
            Dim verticals = lines.Where(Function(l) l IsNot Nothing AndAlso l.Usable AndAlso String.Equals(l.Orientation, "vertical", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()
            Dim horizontals = lines.Where(Function(l) l IsNot Nothing AndAlso l.Usable AndAlso String.Equals(l.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()

            For Each l In verticals.OrderBy(Function(x) LineX(x))
                Dim cand As New PatternReferenceCandidate With {.Line = l, .LineIndex = l.LineIndex, .Orientation = "vertical", .RawCoordinate = LineX(l), .SheetCoordinate = LineSheetX(l), .RawLength = l.RawLength, .RoleCandidate = "vertical_contour_candidate"}
                plan.References.VerticalCandidates.Add(cand)
                Log("[DIMPATTERN][REF][CAND][V] lineIdx=" & cand.LineIndex.ToString(CultureInfo.InvariantCulture) & " x=" & Fmt(cand.RawCoordinate) & " length=" & Fmt(cand.RawLength) & " roleCandidate=" & cand.RoleCandidate)
            Next
            For Each l In horizontals.OrderByDescending(Function(x) LineY(x))
                Dim cand As New PatternReferenceCandidate With {.Line = l, .LineIndex = l.LineIndex, .Orientation = "horizontal", .RawCoordinate = LineY(l), .SheetCoordinate = LineSheetY(l), .RawLength = l.RawLength, .RoleCandidate = "horizontal_contour_candidate"}
                plan.References.HorizontalCandidates.Add(cand)
                Log("[DIMPATTERN][REF][CAND][H] lineIdx=" & cand.LineIndex.ToString(CultureInfo.InvariantCulture) & " y=" & Fmt(cand.RawCoordinate) & " length=" & Fmt(cand.RawLength) & " roleCandidate=" & cand.RoleCandidate)
            Next

            Dim minHoleX = If(plan.Holes.Count = 0, Double.NaN, plan.Holes.Min(Function(h) h.RawCenterX))
            Dim maxHoleX = If(plan.Holes.Count = 0, Double.NaN, plan.Holes.Max(Function(h) h.RawCenterX))
            Dim minHoleY = If(plan.Holes.Count = 0, Double.NaN, plan.Holes.Min(Function(h) h.RawCenterY))
            Dim maxHoleY = If(plan.Holes.Count = 0, Double.NaN, plan.Holes.Max(Function(h) h.RawCenterY))
            Dim leftRefs = plan.References.VerticalCandidates.Where(Function(c) Double.IsNaN(minHoleX) OrElse c.RawCoordinate < minHoleX).ToList()
            Dim rightRefs = plan.References.VerticalCandidates.Where(Function(c) Double.IsNaN(maxHoleX) OrElse c.RawCoordinate > maxHoleX).ToList()
            Dim topRefs = plan.References.HorizontalCandidates.Where(Function(c) Double.IsNaN(maxHoleY) OrElse c.RawCoordinate > maxHoleY).ToList()
            Dim bottomRefs = plan.References.HorizontalCandidates.Where(Function(c) Double.IsNaN(minHoleY) OrElse c.RawCoordinate < minHoleY).ToList()

            plan.References.FoldOuterLeftRef = If(leftRefs.Count > 0, leftRefs.OrderBy(Function(c) c.RawCoordinate).FirstOrDefault(), plan.References.VerticalCandidates.OrderBy(Function(c) c.RawCoordinate).FirstOrDefault())
            plan.References.PatternLeftRef = SelectFunctionalPatternLeftRef(plan, leftRefs)
            plan.References.PatternRightRef = If(rightRefs.Count > 0, rightRefs.OrderByDescending(Function(c) c.RawCoordinate).FirstOrDefault(), plan.References.VerticalCandidates.OrderByDescending(Function(c) c.RawCoordinate).FirstOrDefault())
            plan.References.PatternTopRef = If(topRefs.Count > 0, topRefs.OrderByDescending(Function(c) c.RawCoordinate).FirstOrDefault(), plan.References.HorizontalCandidates.OrderByDescending(Function(c) c.RawCoordinate).FirstOrDefault())
            plan.References.PatternBottomRef = If(bottomRefs.Count > 0, bottomRefs.OrderBy(Function(c) c.RawCoordinate).FirstOrDefault(), plan.References.HorizontalCandidates.OrderBy(Function(c) c.RawCoordinate).FirstOrDefault())
            plan.References.FoldBodyLeftRef = SelectLeftReferenceByExpectedDistance(plan.References.FoldOuterLeftRef, leftRefs, 0.012R)
            plan.References.BodyTopRef = SelectHorizontalReferenceByExpectedCoordinate(topRefs, 0.1785R)
            plan.References.BodyBottomRef = SelectHorizontalReferenceByExpectedCoordinate(bottomRefs, -0.1785R)
            plan.References.FoldTopRef = SelectHorizontalReferenceByExpectedCoordinate(topRefs, 0.183R)
            plan.References.FoldBottomRef = SelectHorizontalReferenceByExpectedCoordinate(bottomRefs, -0.183R)

            plan.References.TotalLeftRef = plan.References.PatternLeftRef
            plan.References.TotalRightRef = plan.References.PatternRightRef
            plan.References.TotalTopRef = plan.References.PatternTopRef
            plan.References.TotalBottomRef = plan.References.PatternBottomRef
            plan.References.ExistingTotalLeftRef = plan.References.TotalLeftRef
            plan.References.ExistingTotalRightRef = plan.References.TotalRightRef
            plan.References.ExistingTotalTopRef = plan.References.TotalTopRef
            plan.References.ExistingTotalBottomRef = plan.References.TotalBottomRef

            LogReferenceSelection("PatternLeftRef", plan.References.PatternLeftRef, plan.References.Policy)
            LogReferenceSelection("PatternRightRef", plan.References.PatternRightRef, plan.References.Policy)
            LogReferenceSelection("PatternTopRef", plan.References.PatternTopRef, plan.References.Policy)
            LogReferenceSelection("PatternBottomRef", plan.References.PatternBottomRef, plan.References.Policy)
            LogResolvedReferenceRole("FoldOuterLeftRef", plan.References.FoldOuterLeftRef)
            LogResolvedReferenceRole("FoldBodyLeftRef", plan.References.FoldBodyLeftRef)
            LogResolvedReferenceRole("BodyTopRef", plan.References.BodyTopRef)
            LogResolvedReferenceRole("BodyBottomRef", plan.References.BodyBottomRef)
            LogResolvedReferenceRole("FoldTopRef", plan.References.FoldTopRef)
            LogResolvedReferenceRole("FoldBottomRef", plan.References.FoldBottomRef)
            LogResolvedReferenceRole("ExistingTotalLeftRef", plan.References.ExistingTotalLeftRef)
            LogResolvedReferenceRole("PatternLeftRef", plan.References.PatternLeftRef)
            LogResolvedReferenceRole("PatternRightRef", plan.References.PatternRightRef)
            LogResolvedReferenceRole("PatternTopRef", plan.References.PatternTopRef)
            LogResolvedReferenceRole("PatternBottomRef", plan.References.PatternBottomRef)
            WarnCloseRefs(plan)
        End Sub

        Private Function SelectFunctionalPatternLeftRef(plan As HolePatternDimensionPlan,
                                                       leftRefs As List(Of PatternReferenceCandidate)) As PatternReferenceCandidate
            Dim candidates = If(leftRefs, New List(Of PatternReferenceCandidate)()).
                Where(Function(c) c IsNot Nothing).
                OrderBy(Function(c) c.RawCoordinate).
                ToList()
            If candidates.Count = 0 Then
                Return plan.References.VerticalCandidates.OrderBy(Function(c) c.RawCoordinate).FirstOrDefault()
            End If
            If candidates.Count = 1 Then Return candidates(0)

            Dim maxLength = candidates.Max(Function(c) c.RawLength)
            Dim fullHeight = candidates.Where(Function(c) c.RawLength >= maxLength * 0.8R).OrderBy(Function(c) c.RawCoordinate).ToList()
            If fullHeight.Count >= 2 Then
                Log("[DIMPATTERN][REF][FUNCTIONAL_LEFT] outerLine=" & fullHeight(0).LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " functionalLine=" & fullHeight(1).LineIndex.ToString(CultureInfo.InvariantCulture) &
                    " reason=second_full_height_left_ref_after_outer_fold")
                Return fullHeight(1)
            End If
            Return candidates.OrderByDescending(Function(c) c.RawLength).ThenBy(Function(c) c.RawCoordinate).FirstOrDefault()
        End Function

        Private Function SelectLeftReferenceByExpectedDistance(baseRef As PatternReferenceCandidate,
                                                              leftRefs As List(Of PatternReferenceCandidate),
                                                              expectedDistance As Double) As PatternReferenceCandidate
            If baseRef Is Nothing OrElse leftRefs Is Nothing OrElse leftRefs.Count = 0 Then Return Nothing
            Dim target = baseRef.RawCoordinate + expectedDistance
            Return leftRefs.Where(Function(c) c IsNot Nothing AndAlso c.RawCoordinate > baseRef.RawCoordinate + ValueTolerance).
                OrderBy(Function(c) Math.Abs(c.RawCoordinate - target)).
                ThenByDescending(Function(c) c.RawLength).
                FirstOrDefault()
        End Function

        Private Function SelectHorizontalReferenceByExpectedCoordinate(refs As List(Of PatternReferenceCandidate),
                                                                      expectedCoordinate As Double) As PatternReferenceCandidate
            If refs Is Nothing OrElse refs.Count = 0 Then Return Nothing
            Return refs.Where(Function(c) c IsNot Nothing).
                OrderBy(Function(c) Math.Abs(c.RawCoordinate - expectedCoordinate)).
                ThenByDescending(Function(c) c.RawLength).
                FirstOrDefault()
        End Function

        Private Sub BuildPlannedItems(plan As HolePatternDimensionPlan, viewInfo As DVGeom2ViewInfo)
            If plan.PatternType = HolePatternType.IrregularPattern OrElse plan.PatternType = HolePatternType.MixedPattern Then
                plan.FallbackMode = "preview_only"
                plan.Warnings.Add("irregular_or_mixed_pattern_preview_only")
                Log("[DIMPATTERN][FALLBACK] type=" & plan.PatternType.ToString() & " action=preview_only")
                Return
            End If

            If plan.Symmetry.HorizontalOk AndAlso plan.References.PatternLeftRef IsNot Nothing AndAlso plan.References.PatternRightRef IsNot Nothing Then
                AddHorizontalSymmetryCenterline(plan, viewInfo)
            End If

            For Each dg In plan.DiameterGroups
                If dg.Holes.Count > 0 Then
                    AddDiameterAnnotation(plan, dg)
                    AddDiameterDimension(plan, dg)
                End If
            Next

            Select Case plan.PatternType
                Case HolePatternType.SingleHole
                    AddSingleHoleDimensions(plan)
                Case HolePatternType.SingleRow
                    AddChainXForRow(plan, plan.Rows(0), "SingleRow")
                    AddTopOrBottomYDimension(plan, plan.Rows(0), "SingleRowY")
                Case HolePatternType.SingleColumn
                    AddChainYForColumn(plan, plan.Columns(0), "SingleColumn")
                    AddXDimensionForColumn(plan, plan.Columns(0), "SingleColumnX")
                Case HolePatternType.SymmetricTwoRows
                    AddChainXForRow(plan, plan.Rows.OrderByDescending(Function(r) r.RawY).First(), "ChainX")
                    AddChainYForColumn(plan, plan.Columns.OrderBy(Function(c) c.RawX).FirstOrDefault(), "ChainY")
                    AddFoldLipDimension(plan, plan.Rows.OrderByDescending(Function(r) r.RawY).FirstOrDefault())
                    AddV3TotalDimensions(plan)
                    AddV3ContourReferenceDimensions(plan)
                    AddExistingTotalDimensions(plan)
                Case HolePatternType.RectangularGrid, HolePatternType.MultipleDiameterGrid, HolePatternType.SymmetricMultiRows
                    AddChainXForRow(plan, plan.Rows.OrderByDescending(Function(r) r.RawY).First(), "ChainX")
                    AddChainYForColumn(plan, plan.Columns.OrderBy(Function(c) c.RawX).First(), "ChainY")
                    AddV3TotalDimensions(plan)
                    AddV3ContourReferenceDimensions(plan)
                    AddExistingTotalDimensions(plan)
            End Select
        End Sub

        Private Sub AddHorizontalSymmetryCenterline(plan As HolePatternDimensionPlan, viewInfo As DVGeom2ViewInfo)
            Dim leftRef = plan.References.PatternLeftRef
            Dim rightRef = plan.References.PatternRightRef
            If leftRef Is Nothing OrElse rightRef Is Nothing Then Return
            Dim cl As New PlannedCenterline With {
                .Name = "HorizontalSymmetryAxis",
                .RawStartX = leftRef.RawCoordinate - plan.PlacementLevels.CenterlineExtensionRaw,
                .RawStartY = plan.Symmetry.AxisY,
                .RawEndX = rightRef.RawCoordinate + plan.PlacementLevels.CenterlineExtensionRaw,
                .RawEndY = plan.Symmetry.AxisY,
                .Style = "CenterLine"
            }
            Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
            If dv IsNot Nothing Then
                Try : dv.ViewToSheet(cl.RawStartX, cl.RawStartY, cl.SheetStartX, cl.SheetStartY) : Catch : End Try
                Try : dv.ViewToSheet(cl.RawEndX, cl.RawEndY, cl.SheetEndX, cl.SheetEndY) : Catch : End Try
            End If
            plan.PlannedCenterlines.Add(cl)
            Log("[DIMPATTERN][LAYOUT][LEVEL] name=axis level=" & plan.PlacementLevels.AxisLevel.ToString(CultureInfo.InvariantCulture))
            Log("[DIMPATTERN][PLAN][CENTERLINE] name=" & cl.Name & " rawStart=(" & Fmt(cl.RawStartX) & ";" & Fmt(cl.RawStartY) & ") rawEnd=(" & Fmt(cl.RawEndX) & ";" & Fmt(cl.RawEndY) & ")")
        End Sub

        Private Sub AddDiameterAnnotation(plan As HolePatternDimensionPlan, dg As HoleDiameterGroup)
            Dim topY = dg.Holes.Max(Function(h) h.RawCenterY)
            Dim target = dg.Holes.
                Where(Function(h) Math.Abs(h.RawCenterY - topY) <= GroupTolerance).
                OrderBy(Function(h) h.RawCenterX).
                FirstOrDefault()
            If target Is Nothing Then Return
            Dim text = dg.Holes.Count.ToString(CultureInfo.InvariantCulture) & "x Ø" & FmtMm(dg.RawDiameter)
            Dim ann As New PlannedAnnotation With {
                .Text = text,
                .TargetHole = target,
                .PlacementSheetX = target.SheetCenterX + plan.PlacementLevels.NoteOffsetXSheet,
                .PlacementSheetY = target.SheetCenterY + plan.PlacementLevels.NoteOffsetYSheet,
                .LeaderTargetSheetX = target.SheetCenterX,
                .LeaderTargetSheetY = target.SheetCenterY
            }
            plan.PlannedAnnotations.Add(ann)
            Log("[DIMPATTERN][LAYOUT][NOTE] x=" & Fmt(ann.PlacementSheetX) & " y=" & Fmt(ann.PlacementSheetY))
            Log("[DIMPATTERN][PLAN][NOTE] text=" & ann.Text & " target=" & target.CircleIndex.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub AddDiameterDimension(plan As HolePatternDimensionPlan, dg As HoleDiameterGroup)
            If plan Is Nothing OrElse dg Is Nothing OrElse dg.Holes.Count = 0 Then Return
            Dim topY = dg.Holes.Max(Function(h) h.RawCenterY)
            Dim target = dg.Holes.
                Where(Function(h) Math.Abs(h.RawCenterY - topY) <= GroupTolerance).
                OrderBy(Function(h) h.RawCenterX).
                FirstOrDefault()
            If target Is Nothing Then Return

            Dim name = "Diameter_" & dg.GroupId.ToString(CultureInfo.InvariantCulture)
            Dim dia As New PlannedDiameterDimension With {
                .Name = name,
                .TargetHole = target,
                .ExpectedValueRaw = dg.RawDiameter,
                .PlacementSheetX = target.SheetCenterX + plan.PlacementLevels.NoteOffsetXSheet,
                .PlacementSheetY = target.SheetCenterY + plan.PlacementLevels.NoteOffsetYSheet
            }
            plan.PlannedDiameterDimensions.Add(dia)
            Log("[DIMPATTERN][PLAN][DIAM] name=" & dia.Name &
                " target=" & target.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                " expected=" & Fmt(dia.ExpectedValueRaw) &
                " placeSheet=(" & Fmt(dia.PlacementSheetX) & ";" & Fmt(dia.PlacementSheetY) & ")")
        End Sub

        Private Sub AddChainXForRow(plan As HolePatternDimensionPlan, row As HoleRow, prefix As String)
            If row Is Nothing OrElse row.HolesSortedByX.Count = 0 OrElse plan.References.PatternLeftRef Is Nothing OrElse plan.References.PatternRightRef Is Nothing Then Return
            Dim holes = row.HolesSortedByX.OrderBy(Function(h) h.RawCenterX).ToList()
            Dim chainY = If(plan.References.PatternTopRef Is Nothing, holes(0).SheetCenterY, plan.References.PatternTopRef.SheetCoordinate + plan.PlacementLevels.ChainOffsetFromTopRefSheet)
            AddPlannedDim(plan, prefix & "_1", "ChainX", "H", "PatternLeftRef", "Hole" & holes(0).CircleIndex.ToString(CultureInfo.InvariantCulture),
                          plan.References.PatternLeftRef.RawCoordinate, holes(0).RawCenterY, holes(0).RawCenterX, holes(0).RawCenterY,
                          Math.Abs(holes(0).RawCenterX - plan.References.PatternLeftRef.RawCoordinate), holes(0).SheetCenterX, chainY,
                          {holes(0)}, {plan.References.PatternLeftRef}, "Dimensions.AddDistanceBetweenObjects")
            For i As Integer = 0 To holes.Count - 2
                AddPlannedDim(plan, prefix & "_" & (i + 2).ToString(CultureInfo.InvariantCulture), "ChainX", "H",
                              "Hole" & holes(i).CircleIndex.ToString(CultureInfo.InvariantCulture), "Hole" & holes(i + 1).CircleIndex.ToString(CultureInfo.InvariantCulture),
                              holes(i).RawCenterX, holes(i).RawCenterY, holes(i + 1).RawCenterX, holes(i + 1).RawCenterY,
                              Math.Abs(holes(i + 1).RawCenterX - holes(i).RawCenterX), (holes(i).SheetCenterX + holes(i + 1).SheetCenterX) / 2.0R, chainY,
                              {holes(i), holes(i + 1)}, New PatternReferenceCandidate() {}, "Dimensions.AddDistanceBetweenObjects")
            Next
            Dim lastHole = holes(holes.Count - 1)
            AddPlannedDim(plan, prefix & "_" & (holes.Count + 1).ToString(CultureInfo.InvariantCulture), "ChainX", "H",
                          "Hole" & lastHole.CircleIndex.ToString(CultureInfo.InvariantCulture), "PatternRightRef",
                          lastHole.RawCenterX, lastHole.RawCenterY, plan.References.PatternRightRef.RawCoordinate, lastHole.RawCenterY,
                          Math.Abs(plan.References.PatternRightRef.RawCoordinate - lastHole.RawCenterX), lastHole.SheetCenterX, chainY,
                          {lastHole}, {plan.References.PatternRightRef}, "Dimensions.AddDistanceBetweenObjects")
            Log("[DIMPATTERN][LAYOUT][LEVEL] name=chainX level=" & plan.PlacementLevels.PatternDimensionLevel.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub AddTopOrBottomYDimension(plan As HolePatternDimensionPlan, row As HoleRow, name As String)
            If row Is Nothing OrElse row.HolesSortedByX.Count = 0 Then Return
            Dim ref = plan.References.PatternTopRef
            If ref Is Nothing Then ref = plan.References.PatternBottomRef
            If ref Is Nothing Then Return
            Dim h = row.HolesSortedByX.OrderBy(Function(x) x.RawCenterX).First()
            Dim placeX = If(plan.References.PatternLeftRef IsNot Nothing, plan.References.PatternLeftRef.SheetCoordinate - plan.PlacementLevels.YDimLeftOffsetSheet, h.SheetCenterX - plan.PlacementLevels.YDimLeftOffsetSheet)
            AddPlannedDim(plan, name, "YPosition", "V", If(ref Is plan.References.PatternTopRef, "PatternTopRef", "PatternBottomRef"), "Row" & row.RowId.ToString(CultureInfo.InvariantCulture),
                          h.RawCenterX, ref.RawCoordinate, h.RawCenterX, row.RawY,
                          Math.Abs(ref.RawCoordinate - row.RawY), placeX, h.SheetCenterY,
                          {h}, {ref}, "Dimensions.AddDistanceBetweenObjects")
        End Sub

        Private Sub AddChainYForColumn(plan As HolePatternDimensionPlan, col As HoleColumn, prefix As String)
            If col Is Nothing OrElse col.HolesSortedByY.Count = 0 OrElse plan.References.PatternTopRef Is Nothing OrElse plan.References.PatternBottomRef Is Nothing Then Return
            Dim holes = col.HolesSortedByY.OrderByDescending(Function(h) h.RawCenterY).ToList()
            Dim chainX = If(plan.References.PatternLeftRef Is Nothing, holes(0).SheetCenterX - plan.PlacementLevels.YDimLeftOffsetSheet, plan.References.PatternLeftRef.SheetCoordinate - plan.PlacementLevels.YDimLeftOffsetSheet)
            AddPlannedDim(plan, prefix & "_1", "ChainY", "V", "PatternTopRef", "Hole" & holes(0).CircleIndex.ToString(CultureInfo.InvariantCulture),
                          holes(0).RawCenterX, plan.References.PatternTopRef.RawCoordinate, holes(0).RawCenterX, holes(0).RawCenterY,
                          Math.Abs(plan.References.PatternTopRef.RawCoordinate - holes(0).RawCenterY), chainX, holes(0).SheetCenterY,
                          {holes(0)}, {plan.References.PatternTopRef}, "Dimensions.AddDistanceBetweenObjects")
            For i As Integer = 0 To holes.Count - 2
                AddPlannedDim(plan, prefix & "_" & (i + 2).ToString(CultureInfo.InvariantCulture), "ChainY", "V",
                              "Hole" & holes(i).CircleIndex.ToString(CultureInfo.InvariantCulture), "Hole" & holes(i + 1).CircleIndex.ToString(CultureInfo.InvariantCulture),
                              holes(i).RawCenterX, holes(i).RawCenterY, holes(i + 1).RawCenterX, holes(i + 1).RawCenterY,
                              Math.Abs(holes(i).RawCenterY - holes(i + 1).RawCenterY), chainX, (holes(i).SheetCenterY + holes(i + 1).SheetCenterY) / 2.0R,
                              {holes(i), holes(i + 1)}, New PatternReferenceCandidate() {}, "Dimensions.AddDistanceBetweenObjects")
            Next
            Dim lastHole = holes(holes.Count - 1)
            AddPlannedDim(plan, prefix & "_" & (holes.Count + 1).ToString(CultureInfo.InvariantCulture), "ChainY", "V",
                          "Hole" & lastHole.CircleIndex.ToString(CultureInfo.InvariantCulture), "PatternBottomRef",
                          lastHole.RawCenterX, lastHole.RawCenterY, lastHole.RawCenterX, plan.References.PatternBottomRef.RawCoordinate,
                          Math.Abs(lastHole.RawCenterY - plan.References.PatternBottomRef.RawCoordinate), chainX, lastHole.SheetCenterY,
                          {lastHole}, {plan.References.PatternBottomRef}, "Dimensions.AddDistanceBetweenObjects")
        End Sub

        Private Sub AddFoldLipDimension(plan As HolePatternDimensionPlan, row As HoleRow)
            If plan Is Nothing OrElse row Is Nothing Then Return
            Dim outerRef = plan.References.FoldOuterLeftRef
            Dim functionalRef = plan.References.PatternLeftRef
            If outerRef Is Nothing OrElse functionalRef Is Nothing Then Return
            If Math.Abs(functionalRef.RawCoordinate - outerRef.RawCoordinate) <= ValueTolerance Then Return
            Dim holes = row.HolesSortedByX.OrderBy(Function(h) h.RawCenterX).ToList()
            If holes.Count = 0 Then Return
            Dim chainY = If(plan.References.PatternTopRef Is Nothing, holes(0).SheetCenterY, plan.References.PatternTopRef.SheetCoordinate + plan.PlacementLevels.ChainOffsetFromTopRefSheet)
            AddPlannedDim(plan, "FoldLipX", "FoldLip", "H", "FoldOuterLeftRef", "PatternLeftRef",
                          outerRef.RawCoordinate, holes(0).RawCenterY, functionalRef.RawCoordinate, holes(0).RawCenterY,
                          Math.Abs(functionalRef.RawCoordinate - outerRef.RawCoordinate), functionalRef.SheetCoordinate, chainY,
                          New HoleInfo() {}, {outerRef, functionalRef}, "Dimensions.AddDistanceBetweenObjects")
        End Sub

        Private Sub AddV3TotalDimensions(plan As HolePatternDimensionPlan)
            If plan Is Nothing Then Return
            If plan.References.TotalLeftRef IsNot Nothing AndAlso plan.References.TotalRightRef IsNot Nothing AndAlso plan.References.PatternTopRef IsNot Nothing Then
                Dim chainY = plan.References.PatternTopRef.SheetCoordinate + plan.PlacementLevels.ChainOffsetFromTopRefSheet
                Dim totalY = chainY + plan.PlacementLevels.TotalDimOffsetFromChainSheet
                AddPlannedDim(plan, "TotalPatternH", "TotalH", "H", "TotalLeftRef", "TotalRightRef",
                              plan.References.TotalLeftRef.RawCoordinate, plan.Symmetry.AxisY, plan.References.TotalRightRef.RawCoordinate, plan.Symmetry.AxisY,
                              Math.Abs(plan.References.TotalRightRef.RawCoordinate - plan.References.TotalLeftRef.RawCoordinate),
                              (plan.References.TotalLeftRef.SheetCoordinate + plan.References.TotalRightRef.SheetCoordinate) / 2.0R, totalY,
                              New HoleInfo() {}, {plan.References.TotalLeftRef, plan.References.TotalRightRef}, "Dimensions.AddDistanceBetweenObjects")
            End If
            If plan.References.TotalTopRef IsNot Nothing AndAlso plan.References.TotalBottomRef IsNot Nothing AndAlso plan.References.PatternLeftRef IsNot Nothing Then
                Dim chainX = plan.References.PatternLeftRef.SheetCoordinate - plan.PlacementLevels.YDimLeftOffsetSheet
                Dim totalX = chainX - plan.PlacementLevels.TotalDimOffsetFromChainSheet
                AddPlannedDim(plan, "TotalPatternV", "TotalV", "V", "TotalTopRef", "TotalBottomRef",
                              plan.Symmetry.AxisX, plan.References.TotalTopRef.RawCoordinate, plan.Symmetry.AxisX, plan.References.TotalBottomRef.RawCoordinate,
                              Math.Abs(plan.References.TotalTopRef.RawCoordinate - plan.References.TotalBottomRef.RawCoordinate),
                              totalX, (plan.References.TotalTopRef.SheetCoordinate + plan.References.TotalBottomRef.SheetCoordinate) / 2.0R,
                              New HoleInfo() {}, {plan.References.TotalTopRef, plan.References.TotalBottomRef}, "Dimensions.AddDistanceBetweenObjects")
            End If
        End Sub

        Private Sub AddV3ContourReferenceDimensions(plan As HolePatternDimensionPlan)
            If plan Is Nothing Then Return
            Dim chainY As Double = 0.0R
            If plan.References.PatternTopRef IsNot Nothing Then
                chainY = plan.References.PatternTopRef.SheetCoordinate + plan.PlacementLevels.ChainOffsetFromTopRefSheet
            End If

            If plan.References.FoldOuterLeftRef IsNot Nothing AndAlso plan.References.PatternRightRef IsNot Nothing Then
                AddPlannedDim(plan, "ContourOuterH_915", "ContourH", "H", "FoldOuterLeftRef", "PatternRightRef",
                              plan.References.FoldOuterLeftRef.RawCoordinate, plan.Symmetry.AxisY, plan.References.PatternRightRef.RawCoordinate, plan.Symmetry.AxisY,
                              Math.Abs(plan.References.PatternRightRef.RawCoordinate - plan.References.FoldOuterLeftRef.RawCoordinate),
                              (plan.References.FoldOuterLeftRef.SheetCoordinate + plan.References.PatternRightRef.SheetCoordinate) / 2.0R,
                              chainY + plan.PlacementLevels.TotalDimOffsetFromChainSheet * 2.0R,
                              New HoleInfo() {}, {plan.References.FoldOuterLeftRef, plan.References.PatternRightRef}, "Dimensions.AddDistanceBetweenObjects")
            End If

            If plan.References.FoldBodyLeftRef IsNot Nothing AndAlso plan.References.PatternRightRef IsNot Nothing Then
                AddPlannedDim(plan, "ContourBodyH_903", "ContourH", "H", "FoldBodyLeftRef", "PatternRightRef",
                              plan.References.FoldBodyLeftRef.RawCoordinate, plan.Symmetry.AxisY, plan.References.PatternRightRef.RawCoordinate, plan.Symmetry.AxisY,
                              Math.Abs(plan.References.PatternRightRef.RawCoordinate - plan.References.FoldBodyLeftRef.RawCoordinate),
                              (plan.References.FoldBodyLeftRef.SheetCoordinate + plan.References.PatternRightRef.SheetCoordinate) / 2.0R,
                              chainY + plan.PlacementLevels.TotalDimOffsetFromChainSheet * 0.55R,
                              New HoleInfo() {}, {plan.References.FoldBodyLeftRef, plan.References.PatternRightRef}, "Dimensions.AddDistanceBetweenObjects")
            End If

            If plan.References.FoldOuterLeftRef IsNot Nothing AndAlso plan.References.FoldBodyLeftRef IsNot Nothing AndAlso plan.References.PatternBottomRef IsNot Nothing Then
                AddPlannedDim(plan, "FoldLipBottomX_12", "FoldLip", "H", "FoldOuterLeftRef", "FoldBodyLeftRef",
                              plan.References.FoldOuterLeftRef.RawCoordinate, plan.References.PatternBottomRef.RawCoordinate, plan.References.FoldBodyLeftRef.RawCoordinate, plan.References.PatternBottomRef.RawCoordinate,
                              Math.Abs(plan.References.FoldBodyLeftRef.RawCoordinate - plan.References.FoldOuterLeftRef.RawCoordinate),
                              plan.References.FoldBodyLeftRef.SheetCoordinate,
                              plan.References.PatternBottomRef.SheetCoordinate - plan.PlacementLevels.TotalDimOffsetFromChainSheet,
                              New HoleInfo() {}, {plan.References.FoldOuterLeftRef, plan.References.FoldBodyLeftRef}, "Dimensions.AddDistanceBetweenObjects")
            End If

            If plan.References.BodyTopRef IsNot Nothing AndAlso plan.References.BodyBottomRef IsNot Nothing AndAlso plan.References.PatternLeftRef IsNot Nothing Then
                Dim chainX = plan.References.PatternLeftRef.SheetCoordinate - plan.PlacementLevels.YDimLeftOffsetSheet
                AddPlannedDim(plan, "BodyHeightV_357", "ContourV", "V", "BodyTopRef", "BodyBottomRef",
                              plan.Symmetry.AxisX, plan.References.BodyTopRef.RawCoordinate, plan.Symmetry.AxisX, plan.References.BodyBottomRef.RawCoordinate,
                              Math.Abs(plan.References.BodyTopRef.RawCoordinate - plan.References.BodyBottomRef.RawCoordinate),
                              chainX - plan.PlacementLevels.TotalDimOffsetFromChainSheet * 0.45R,
                              (plan.References.BodyTopRef.SheetCoordinate + plan.References.BodyBottomRef.SheetCoordinate) / 2.0R,
                              New HoleInfo() {}, {plan.References.BodyTopRef, plan.References.BodyBottomRef}, "Dimensions.AddDistanceBetweenObjects")
            End If

            If plan.References.FoldTopRef IsNot Nothing AndAlso plan.References.FoldBottomRef IsNot Nothing AndAlso plan.References.PatternRightRef IsNot Nothing Then
                AddPlannedDim(plan, "RightFoldHeightV_366", "ContourV", "V", "FoldTopRef", "FoldBottomRef",
                              plan.References.PatternRightRef.RawCoordinate, plan.References.FoldTopRef.RawCoordinate, plan.References.PatternRightRef.RawCoordinate, plan.References.FoldBottomRef.RawCoordinate,
                              Math.Abs(plan.References.FoldTopRef.RawCoordinate - plan.References.FoldBottomRef.RawCoordinate),
                              plan.References.PatternRightRef.SheetCoordinate + plan.PlacementLevels.TotalDimOffsetFromChainSheet * 1.35R,
                              (plan.References.FoldTopRef.SheetCoordinate + plan.References.FoldBottomRef.SheetCoordinate) / 2.0R,
                              New HoleInfo() {}, {plan.References.FoldTopRef, plan.References.FoldBottomRef}, "Dimensions.AddDistanceBetweenObjects")
            End If
        End Sub

        Private Sub AddXDimensionForColumn(plan As HolePatternDimensionPlan, col As HoleColumn, name As String)
            If col Is Nothing OrElse col.HolesSortedByY.Count = 0 Then Return
            Dim ref = plan.References.PatternLeftRef
            If ref Is Nothing Then ref = plan.References.PatternRightRef
            If ref Is Nothing Then Return
            Dim h = col.HolesSortedByY.OrderByDescending(Function(x) x.RawCenterY).First()
            AddPlannedDim(plan, name, "XPosition", "H", If(ref Is plan.References.PatternLeftRef, "PatternLeftRef", "PatternRightRef"), "Column" & col.ColumnId.ToString(CultureInfo.InvariantCulture),
                          ref.RawCoordinate, h.RawCenterY, col.RawX, h.RawCenterY,
                          Math.Abs(col.RawX - ref.RawCoordinate), h.SheetCenterX, h.SheetCenterY,
                          {h}, {ref}, "Dimensions.AddDistanceBetweenObjects")
        End Sub

        Private Sub AddSingleHoleDimensions(plan As HolePatternDimensionPlan)
            Dim h = plan.Holes.FirstOrDefault()
            If h Is Nothing Then Return
            If plan.References.PatternLeftRef IsNot Nothing Then
                AddPlannedDim(plan, "HoleX", "XPosition", "H", "PatternLeftRef", "Hole" & h.CircleIndex.ToString(CultureInfo.InvariantCulture),
                              plan.References.PatternLeftRef.RawCoordinate, h.RawCenterY, h.RawCenterX, h.RawCenterY,
                              Math.Abs(h.RawCenterX - plan.References.PatternLeftRef.RawCoordinate), h.SheetCenterX, h.SheetCenterY,
                              {h}, {plan.References.PatternLeftRef}, "Dimensions.AddDistanceBetweenObjects")
            End If
            If plan.References.PatternTopRef IsNot Nothing Then
                AddPlannedDim(plan, "HoleY", "YPosition", "V", "PatternTopRef", "Hole" & h.CircleIndex.ToString(CultureInfo.InvariantCulture),
                              h.RawCenterX, plan.References.PatternTopRef.RawCoordinate, h.RawCenterX, h.RawCenterY,
                              Math.Abs(plan.References.PatternTopRef.RawCoordinate - h.RawCenterY), h.SheetCenterX, h.SheetCenterY,
                              {h}, {plan.References.PatternTopRef}, "Dimensions.AddDistanceBetweenObjects")
            End If
        End Sub

        Private Sub AddExistingTotalDimensions(plan As HolePatternDimensionPlan)
            If plan.References.TotalLeftRef IsNot Nothing AndAlso plan.References.TotalRightRef IsNot Nothing Then
                AddPlannedDim(plan, "ExistingTotalH", "ExistingTotal", "H", "TotalLeftRef", "TotalRightRef",
                              plan.References.TotalLeftRef.RawCoordinate, 0.0R, plan.References.TotalRightRef.RawCoordinate, 0.0R,
                              Math.Abs(plan.References.TotalRightRef.RawCoordinate - plan.References.TotalLeftRef.RawCoordinate), 0.0R, 0.0R,
                              New HoleInfo() {}, {plan.References.TotalLeftRef, plan.References.TotalRightRef}, "PreserveExisting")
            End If
            If plan.References.TotalTopRef IsNot Nothing AndAlso plan.References.TotalBottomRef IsNot Nothing Then
                AddPlannedDim(plan, "ExistingTotalV", "ExistingTotal", "V", "TotalTopRef", "TotalBottomRef",
                              0.0R, plan.References.TotalTopRef.RawCoordinate, 0.0R, plan.References.TotalBottomRef.RawCoordinate,
                              Math.Abs(plan.References.TotalTopRef.RawCoordinate - plan.References.TotalBottomRef.RawCoordinate), 0.0R, 0.0R,
                              New HoleInfo() {}, {plan.References.TotalTopRef, plan.References.TotalBottomRef}, "PreserveExisting")
            End If
            Log("[DIMPATTERN][LAYOUT][LEVEL] name=total level=" & plan.PlacementLevels.TotalDimensionLevel.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub AddPlannedDim(plan As HolePatternDimensionPlan,
                                  name As String,
                                  dimType As String,
                                  orientation As String,
                                  fromRole As String,
                                  toRole As String,
                                  fromX As Double,
                                  fromY As Double,
                                  toX As Double,
                                  toY As Double,
                                  expected As Double,
                                  placeX As Double,
                                  placeY As Double,
                                  sourceHoles As IEnumerable(Of HoleInfo),
                                  sourceLines As IEnumerable(Of PatternReferenceCandidate),
                                  method As String)
            Dim d As New PlannedDimension With {
                .Name = name,
                .DimType = dimType,
                .Orientation = orientation,
                .FromRole = fromRole,
                .ToRole = toRole,
                .FromRawX = fromX,
                .FromRawY = fromY,
                .ToRawX = toX,
                .ToRawY = toY,
                .ExpectedValueRaw = expected,
                .PlacementSheetX = placeX,
                .PlacementSheetY = placeY,
                .Level = If(String.Equals(dimType, "ExistingTotal", StringComparison.OrdinalIgnoreCase), plan.PlacementLevels.TotalDimensionLevel, plan.PlacementLevels.PatternDimensionLevel),
                .CreationMethod = method
            }
            If sourceHoles IsNot Nothing Then d.SourceHoles.AddRange(sourceHoles)
            If sourceLines IsNot Nothing Then d.SourceLines.AddRange(sourceLines)
            plan.PlannedDimensions.Add(d)
            Log("[DIMPATTERN][PLAN][DIM] name=" & d.Name & " expected=" & Fmt(d.ExpectedValueRaw) & " from=" & d.FromRole & " to=" & d.ToRole)
        End Sub

        Private Sub ResolvePlanSheetCoordinates(plan As HolePatternDimensionPlan, viewInfo As DVGeom2ViewInfo)
            Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
            For Each d In plan.PlannedDimensions
                If d Is Nothing Then Continue For
                ResolveDimensionEndpointSheet(plan, d, True, dv)
                ResolveDimensionEndpointSheet(plan, d, False, dv)
                AdjustPlannedDimensionPlacementOutsidePiece(plan, d)
                Log("[DIMPATTERN][PLAN][DIM][COORD] name=" & d.Name &
                    " fromRaw=(" & Fmt(d.FromRawX) & ";" & Fmt(d.FromRawY) & ")" &
                    " toRaw=(" & Fmt(d.ToRawX) & ";" & Fmt(d.ToRawY) & ")" &
                    " fromSheet=(" & Fmt(d.FromSheetX) & ";" & Fmt(d.FromSheetY) & ")" &
                    " toSheet=(" & Fmt(d.ToSheetX) & ";" & Fmt(d.ToSheetY) & ")" &
                    " placeSheet=(" & Fmt(d.PlacementSheetX) & ";" & Fmt(d.PlacementSheetY) & ")")
            Next

            For Each a In plan.PlannedAnnotations
                If a Is Nothing Then Continue For
                If a.TargetHole IsNot Nothing Then
                    a.TargetRawX = a.TargetHole.RawCenterX
                    a.TargetRawY = a.TargetHole.RawCenterY
                End If
                Log("[DIMPATTERN][PLAN][NOTE][COORD] text=""" & a.Text & """" &
                    " targetRaw=(" & Fmt(a.TargetRawX) & ";" & Fmt(a.TargetRawY) & ")" &
                    " targetSheet=(" & Fmt(a.LeaderTargetSheetX) & ";" & Fmt(a.LeaderTargetSheetY) & ")" &
                    " placeSheet=(" & Fmt(a.PlacementSheetX) & ";" & Fmt(a.PlacementSheetY) & ")")
            Next

            For Each dia In plan.PlannedDiameterDimensions
                If dia Is Nothing OrElse dia.TargetHole Is Nothing Then Continue For
                Log("[DIMPATTERN][PLAN][DIAM][COORD] name=" & dia.Name &
                    " target=" & dia.TargetHole.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                    " targetSheet=(" & Fmt(dia.TargetHole.SheetCenterX) & ";" & Fmt(dia.TargetHole.SheetCenterY) & ")" &
                    " placeSheet=(" & Fmt(dia.PlacementSheetX) & ";" & Fmt(dia.PlacementSheetY) & ")" &
                    " expected=" & Fmt(dia.ExpectedValueRaw))
            Next

            For Each c In plan.PlannedCenterlines
                If c Is Nothing Then Continue For
                If dv IsNot Nothing AndAlso (c.SheetStartX = 0.0R AndAlso c.SheetStartY = 0.0R AndAlso c.SheetEndX = 0.0R AndAlso c.SheetEndY = 0.0R) Then
                    Try : dv.ViewToSheet(c.RawStartX, c.RawStartY, c.SheetStartX, c.SheetStartY) : Catch : End Try
                    Try : dv.ViewToSheet(c.RawEndX, c.RawEndY, c.SheetEndX, c.SheetEndY) : Catch : End Try
                End If
                Log("[DIMPATTERN][PLAN][CENTERLINE][COORD] name=" & c.Name &
                    " rawStart=(" & Fmt(c.RawStartX) & ";" & Fmt(c.RawStartY) & ")" &
                    " rawEnd=(" & Fmt(c.RawEndX) & ";" & Fmt(c.RawEndY) & ")" &
                    " sheetStart=(" & Fmt(c.SheetStartX) & ";" & Fmt(c.SheetStartY) & ")" &
                    " sheetEnd=(" & Fmt(c.SheetEndX) & ";" & Fmt(c.SheetEndY) & ")")
            Next
        End Sub

        Private Sub ResolveDimensionEndpointSheet(plan As HolePatternDimensionPlan, d As PlannedDimension, isFrom As Boolean, dv As DrawingView)
            Dim role = If(isFrom, d.FromRole, d.ToRole)
            Dim rawX = If(isFrom, d.FromRawX, d.ToRawX)
            Dim rawY = If(isFrom, d.FromRawY, d.ToRawY)
            Dim sx As Double = Double.NaN
            Dim sy As Double = Double.NaN

            Dim hole = ResolveHole(plan, role, d, isFrom)
            If hole IsNot Nothing Then
                sx = hole.SheetCenterX
                sy = hole.SheetCenterY
            Else
                Dim ref = ResolveReference(plan, role)
                If ref IsNot Nothing Then
                    If String.Equals(ref.Orientation, "vertical", StringComparison.OrdinalIgnoreCase) Then
                        sx = ref.SheetCoordinate
                        If dv IsNot Nothing Then
                            Dim tmpX As Double = 0.0R
                            Dim tmpY As Double = 0.0R
                            Try
                                dv.ViewToSheet(ref.RawCoordinate, rawY, tmpX, tmpY)
                                sy = tmpY
                            Catch
                                sy = d.PlacementSheetY
                            End Try
                        Else
                            sy = d.PlacementSheetY
                        End If
                    Else
                        sy = ref.SheetCoordinate
                        If dv IsNot Nothing Then
                            Dim tmpX As Double = 0.0R
                            Dim tmpY As Double = 0.0R
                            Try
                                dv.ViewToSheet(rawX, ref.RawCoordinate, tmpX, tmpY)
                                sx = tmpX
                            Catch
                                sx = d.PlacementSheetX
                            End Try
                        Else
                            sx = d.PlacementSheetX
                        End If
                    End If
                ElseIf dv IsNot Nothing Then
                    Try : dv.ViewToSheet(rawX, rawY, sx, sy) : Catch : End Try
                End If
            End If

            If isFrom Then
                d.FromSheetX = sx
                d.FromSheetY = sy
            Else
                d.ToSheetX = sx
                d.ToSheetY = sy
            End If
        End Sub

        Private Sub AdjustPlannedDimensionPlacementOutsidePiece(plan As HolePatternDimensionPlan, d As PlannedDimension)
            If plan Is Nothing OrElse d Is Nothing OrElse String.Equals(d.DimType, "ExistingTotal", StringComparison.OrdinalIgnoreCase) Then Return
            Dim leftX As Double = Double.NaN
            Dim rightX As Double = Double.NaN
            Dim topY As Double = Double.NaN
            Dim bottomY As Double = Double.NaN
            If plan.References.PatternLeftRef IsNot Nothing Then leftX = plan.References.PatternLeftRef.SheetCoordinate
            If plan.References.FoldOuterLeftRef IsNot Nothing Then leftX = If(Double.IsNaN(leftX), plan.References.FoldOuterLeftRef.SheetCoordinate, Math.Min(leftX, plan.References.FoldOuterLeftRef.SheetCoordinate))
            If plan.References.PatternRightRef IsNot Nothing Then rightX = plan.References.PatternRightRef.SheetCoordinate
            If plan.References.PatternTopRef IsNot Nothing Then topY = plan.References.PatternTopRef.SheetCoordinate
            If plan.References.PatternBottomRef IsNot Nothing Then bottomY = plan.References.PatternBottomRef.SheetCoordinate
            If Double.IsNaN(leftX) OrElse Double.IsNaN(rightX) OrElse Double.IsNaN(topY) OrElse Double.IsNaN(bottomY) Then Return

            Dim h = Math.Abs(topY - bottomY)
            Dim w = Math.Abs(rightX - leftX)
            Dim gap = Math.Max(0.006R, Math.Min(w, h) * 0.16R)
            Dim stepGap = Math.Max(0.005R, gap * 0.75R)

            If String.Equals(d.Orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                If String.Equals(d.Name, "FoldLipBottomX_12", StringComparison.OrdinalIgnoreCase) Then
                    d.PlacementSheetY = bottomY - stepGap
                ElseIf String.Equals(d.DimType, "ContourH", StringComparison.OrdinalIgnoreCase) Then
                    If d.Name.IndexOf("915", StringComparison.OrdinalIgnoreCase) >= 0 Then
                        d.PlacementSheetY = topY + gap + stepGap * 2.0R
                    ElseIf d.Name.IndexOf("904", StringComparison.OrdinalIgnoreCase) >= 0 OrElse String.Equals(d.Name, "TotalPatternH", StringComparison.OrdinalIgnoreCase) Then
                        d.PlacementSheetY = topY + gap + stepGap
                    Else
                        d.PlacementSheetY = topY + gap + stepGap * 0.35R
                    End If
                Else
                    d.PlacementSheetY = Math.Max(d.PlacementSheetY, topY + gap)
                End If
            ElseIf String.Equals(d.Orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                If String.Equals(d.Name, "RightFoldHeightV_366", StringComparison.OrdinalIgnoreCase) Then
                    d.PlacementSheetX = rightX + gap + stepGap
                ElseIf String.Equals(d.DimType, "TotalV", StringComparison.OrdinalIgnoreCase) Then
                    d.PlacementSheetX = leftX - gap - stepGap * 2.0R
                ElseIf String.Equals(d.DimType, "ContourV", StringComparison.OrdinalIgnoreCase) Then
                    d.PlacementSheetX = leftX - gap - stepGap
                Else
                    d.PlacementSheetX = Math.Min(d.PlacementSheetX, leftX - gap)
                End If
            End If
            Log("[DIMPATTERN][PLACE][OUTSIDE] name=" & d.Name &
                " orientation=" & d.Orientation &
                " placementSheet=(" & Fmt(d.PlacementSheetX) & ";" & Fmt(d.PlacementSheetY) & ")" &
                " bodyBox=(" & Fmt(leftX) & ";" & Fmt(bottomY) & ")-(" & Fmt(rightX) & ";" & Fmt(topY) & ")")
        End Sub

        Private Sub ValidatePlannedGeometry(plan As HolePatternDimensionPlan, viewInfo As DVGeom2ViewInfo)
            Dim allSafe As Boolean = True
            For Each c In plan.PlannedCenterlines
                If c Is Nothing Then Continue For
                c.InsideSheet = PointsInsideSheet(viewInfo, New Double() {c.SheetStartX, c.SheetEndX}, New Double() {c.SheetStartY, c.SheetEndY})
                c.NearView = PointsNearView(viewInfo, New Double() {c.SheetStartX, c.SheetEndX}, New Double() {c.SheetStartY, c.SheetEndY})
                c.SafeToDraw = c.InsideSheet AndAlso c.NearView
                c.GuardMessage = If(c.SafeToDraw, "ok", "centerline_outside_safe_zone")
                allSafe = allSafe AndAlso c.SafeToDraw
                Log("[DIMPATTERN][GUARD][CENTERLINE] name=" & c.Name & " insideSheet=" & c.InsideSheet.ToString() & " nearView=" & c.NearView.ToString() & " safe=" & c.SafeToDraw.ToString())
            Next
            For Each a In plan.PlannedAnnotations
                If a Is Nothing Then Continue For
                a.InsideSheet = PointsInsideSheet(viewInfo, New Double() {a.PlacementSheetX, a.LeaderTargetSheetX}, New Double() {a.PlacementSheetY, a.LeaderTargetSheetY})
                a.NearView = PointsNearView(viewInfo, New Double() {a.PlacementSheetX, a.LeaderTargetSheetX}, New Double() {a.PlacementSheetY, a.LeaderTargetSheetY})
                a.SafeToDraw = a.InsideSheet AndAlso a.NearView
                a.GuardMessage = If(a.SafeToDraw, "ok", "annotation_outside_safe_zone")
                allSafe = allSafe AndAlso a.SafeToDraw
                Log("[DIMPATTERN][GUARD][NOTE] text=""" & a.Text & """ insideSheet=" & a.InsideSheet.ToString() & " nearView=" & a.NearView.ToString() & " safe=" & a.SafeToDraw.ToString())
            Next
            For Each dia In plan.PlannedDiameterDimensions
                If dia Is Nothing OrElse dia.TargetHole Is Nothing Then Continue For
                dia.InsideSheet = PointsInsideSheet(viewInfo,
                    New Double() {dia.TargetHole.SheetCenterX, dia.PlacementSheetX},
                    New Double() {dia.TargetHole.SheetCenterY, dia.PlacementSheetY})
                dia.NearView = PointsNearView(viewInfo,
                    New Double() {dia.TargetHole.SheetCenterX, dia.PlacementSheetX},
                    New Double() {dia.TargetHole.SheetCenterY, dia.PlacementSheetY})
                dia.SafeToDraw = dia.InsideSheet AndAlso dia.NearView AndAlso dia.ExpectedValueRaw > ValueTolerance
                dia.GuardMessage = If(dia.SafeToDraw, "ok", "diameter_dimension_outside_safe_zone")
                allSafe = allSafe AndAlso dia.SafeToDraw
                Log("[DIMPATTERN][GUARD][DIAM] name=" & dia.Name &
                    " insideSheet=" & dia.InsideSheet.ToString() &
                    " nearView=" & dia.NearView.ToString() &
                    " expected=" & Fmt(dia.ExpectedValueRaw) &
                    " safe=" & dia.SafeToDraw.ToString())
            Next
            For Each d In plan.PlannedDimensions
                If d Is Nothing OrElse String.Equals(d.DimType, "ExistingTotal", StringComparison.OrdinalIgnoreCase) Then Continue For
                d.InsideSheet = PointsInsideSheet(viewInfo, New Double() {d.FromSheetX, d.ToSheetX, d.PlacementSheetX}, New Double() {d.FromSheetY, d.ToSheetY, d.PlacementSheetY})
                d.NearView = PointsNearView(viewInfo, New Double() {d.FromSheetX, d.ToSheetX, d.PlacementSheetX}, New Double() {d.FromSheetY, d.ToSheetY, d.PlacementSheetY})
                Dim sheetSpan = Math.Sqrt(Math.Pow(d.ToSheetX - d.FromSheetX, 2.0R) + Math.Pow(d.ToSheetY - d.FromSheetY, 2.0R))
                Dim endpointsDistinct = d.ExpectedValueRaw <= ValueTolerance OrElse sheetSpan > 0.000001R
                d.SafeToDraw = d.InsideSheet AndAlso d.NearView AndAlso endpointsDistinct
                d.GuardMessage = If(d.SafeToDraw, "ok", If(Not endpointsDistinct, "dimension_sheet_endpoints_collapsed", "dimension_outside_safe_zone"))
                allSafe = allSafe AndAlso d.SafeToDraw
                Log("[DIMPATTERN][GUARD][DIM] name=" & d.Name &
                    " insideSheet=" & d.InsideSheet.ToString() &
                    " nearView=" & d.NearView.ToString() &
                    " endpointsDistinct=" & endpointsDistinct.ToString() &
                    " sheetSpan=" & Fmt(sheetSpan) &
                    " safe=" & d.SafeToDraw.ToString())
            Next
            plan.AllPlannedGeometrySafe = allSafe
            Log("[DIMPATTERN][GUARD][SUMMARY] allPlannedGeometrySafe=" & allSafe.ToString())
        End Sub

        Private Function PointsInsideSheet(viewInfo As DVGeom2ViewInfo, xs As IEnumerable(Of Double), ys As IEnumerable(Of Double)) As Boolean
            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            Dim width As Double = 1.5R
            Dim height As Double = 1.5R
            If sheet IsNot Nothing Then
                Try : width = CDbl(CallByName(sheet, "Width", CallType.Get)) : Catch : End Try
                Try : height = CDbl(CallByName(sheet, "Height", CallType.Get)) : Catch : End Try
            End If
            Return xs.All(Function(x) Not Double.IsNaN(x) AndAlso x >= -0.02R AndAlso x <= width + 0.02R) AndAlso
                   ys.All(Function(y) Not Double.IsNaN(y) AndAlso y >= -0.02R AndAlso y <= height + 0.02R)
        End Function

        Private Function PointsNearView(viewInfo As DVGeom2ViewInfo, xs As IEnumerable(Of Double), ys As IEnumerable(Of Double)) As Boolean
            If Not (viewInfo.SheetMinX.HasValue AndAlso viewInfo.SheetMaxX.HasValue AndAlso viewInfo.SheetMinY.HasValue AndAlso viewInfo.SheetMaxY.HasValue) Then Return False
            Dim margin As Double = 0.06R
            Return xs.All(Function(x) Not Double.IsNaN(x) AndAlso x >= viewInfo.SheetMinX.Value - margin AndAlso x <= viewInfo.SheetMaxX.Value + margin) AndAlso
                   ys.All(Function(y) Not Double.IsNaN(y) AndAlso y >= viewInfo.SheetMinY.Value - margin AndAlso y <= viewInfo.SheetMaxY.Value + margin)
        End Function

        Private Function IsRectangularGrid(plan As HolePatternDimensionPlan) As Boolean
            If plan.Rows.Count = 0 OrElse plan.Columns.Count = 0 Then Return False
            For Each row In plan.Rows
                Dim ids = row.HolesSortedByX.Select(Function(h) h.ColumnId).OrderBy(Function(id) id).ToList()
                If ids.Count <> plan.Columns.Count Then Return False
                For Each col In plan.Columns
                    If Not ids.Contains(col.ColumnId) Then Return False
                Next
            Next
            For Each col In plan.Columns
                If col.HolesSortedByY.Count <> plan.Rows.Count Then Return False
            Next
            Return True
        End Function

        Private Function RowsShareColumns(plan As HolePatternDimensionPlan) As Boolean
            If plan.Rows.Count < 2 Then Return False
            Dim first = String.Join(",", plan.Rows(0).HolesSortedByX.Select(Function(h) h.ColumnId.ToString(CultureInfo.InvariantCulture)).ToArray())
            For Each row In plan.Rows.Skip(1)
                Dim current = String.Join(",", row.HolesSortedByX.Select(Function(h) h.ColumnId.ToString(CultureInfo.InvariantCulture)).ToArray())
                If Not String.Equals(first, current, StringComparison.OrdinalIgnoreCase) Then Return False
            Next
            Return True
        End Function

        Private Function AreValuesSymmetric(values As List(Of Double), axis As Double, tol As Double) As Boolean
            If values Is Nothing OrElse values.Count <= 1 Then Return False
            For Each v In values
                Dim mirror = (2.0R * axis) - v
                If Not values.Any(Function(x) Math.Abs(x - mirror) <= tol) Then Return False
            Next
            Return True
        End Function

        Private Function FindNearestIndex(values As List(Of Double), value As Double, tol As Double) As Integer
            If values Is Nothing OrElse values.Count = 0 Then Return -1
            Dim bestIdx As Integer = 0
            Dim bestDist As Double = Double.MaxValue
            For i As Integer = 0 To values.Count - 1
                Dim d = Math.Abs(values(i) - value)
                If d < bestDist Then
                    bestDist = d
                    bestIdx = i
                End If
            Next
            Return bestIdx
        End Function

        Private Sub LogReferenceSelection(role As String, cand As PatternReferenceCandidate, policy As PatternReferencePolicy)
            If cand Is Nothing Then
                Log("[DIMPATTERN][REF][SELECT] role=" & role & " lineIdx=0 x=NaN policy=" & policy.ToString() & " reason=missing")
                Return
            End If
            Dim coordName = If(String.Equals(cand.Orientation, "vertical", StringComparison.OrdinalIgnoreCase), " x=", " y=")
            Log("[DIMPATTERN][REF][SELECT] role=" & role &
                " lineIdx=" & cand.LineIndex.ToString(CultureInfo.InvariantCulture) &
                coordName & Fmt(cand.RawCoordinate) &
                " policy=" & policy.ToString())
        End Sub

        Private Sub LogResolvedReferenceRole(role As String, cand As PatternReferenceCandidate)
            If cand Is Nothing Then
                Log("[DIMPATTERN][REF][RESOLVED] role=" & role & " missing=True")
                Return
            End If
            Dim coordName = If(String.Equals(cand.Orientation, "vertical", StringComparison.OrdinalIgnoreCase), "x", "y")
            Log("[DIMPATTERN][REF][RESOLVED] role=" & role &
                " lineIdx=" & cand.LineIndex.ToString(CultureInfo.InvariantCulture) &
                " orientation=" & cand.Orientation &
                " raw" & coordName.ToUpperInvariant() & "=" & Fmt(cand.RawCoordinate) &
                " sheet" & coordName.ToUpperInvariant() & "=" & Fmt(cand.SheetCoordinate) &
                " lengthRaw=" & Fmt(cand.RawLength))
        End Sub

        Private Sub WarnCloseRefs(plan As HolePatternDimensionPlan)
            Dim closeTol As Double = 0.02R
            Dim orderedLeft = plan.References.VerticalCandidates.OrderBy(Function(c) c.RawCoordinate).ToList()
            Dim left = orderedLeft.Where(Function(c) orderedLeft.Count > 0 AndAlso Math.Abs(c.RawCoordinate - orderedLeft(0).RawCoordinate) <= closeTol).ToList()
            If left.Count > 1 Then
                Dim values = String.Join(",", left.Select(Function(c) Fmt(c.RawCoordinate)).ToArray())
                plan.Warnings.Add("multiple_left_refs_close values=" & values)
                Log("[DIMPATTERN][REF][WARNING] reason=multiple_left_refs_close values=" & values)
            End If
            Dim orderedTop = plan.References.HorizontalCandidates.OrderByDescending(Function(c) c.RawCoordinate).ToList()
            Dim top = orderedTop.Where(Function(c) orderedTop.Count > 0 AndAlso Math.Abs(c.RawCoordinate - orderedTop(0).RawCoordinate) <= closeTol).ToList()
            If top.Count > 1 Then
                Dim values = String.Join(",", top.Select(Function(c) Fmt(c.RawCoordinate)).ToArray())
                plan.Warnings.Add("multiple_top_refs_close values=" & values)
                Log("[DIMPATTERN][REF][WARNING] reason=multiple_top_refs_close values=" & values)
            End If
        End Sub

        Private Sub WritePlanArtifact(plan As HolePatternDimensionPlan, logsFolder As String)
            Try
                If String.IsNullOrWhiteSpace(logsFolder) Then logsFolder = DVGeometryAuditController.GetLogsFolder()
                If Not Directory.Exists(logsFolder) Then Directory.CreateDirectory(logsFolder)
                Dim planPath As String = System.IO.Path.Combine(logsFolder, "dimpattern_plan_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".txt")
                Dim sb As New StringBuilder()
                sb.AppendLine("[DIMPATTERN][PLAN]")
                sb.AppendLine("ViewName=" & plan.ViewName)
                sb.AppendLine("HoleCount=" & plan.HoleCount.ToString(CultureInfo.InvariantCulture))
                sb.AppendLine("PatternType=" & plan.PatternType.ToString())
                sb.AppendLine("Rows=" & plan.Rows.Count.ToString(CultureInfo.InvariantCulture))
                sb.AppendLine("Columns=" & plan.Columns.Count.ToString(CultureInfo.InvariantCulture))
                sb.AppendLine("DiameterGroups=" & plan.DiameterGroups.Count.ToString(CultureInfo.InvariantCulture))
                sb.AppendLine("SymmetryMode=" & plan.Symmetry.Mode.ToString())
                sb.AppendLine("AxisX=" & Fmt(plan.Symmetry.AxisX))
                sb.AppendLine("AxisY=" & Fmt(plan.Symmetry.AxisY))
                sb.AppendLine("FallbackMode=" & plan.FallbackMode)
                sb.AppendLine("AllPlannedGeometrySafe=" & plan.AllPlannedGeometrySafe.ToString())
                sb.AppendLine()
                sb.AppendLine("[REFERENCES]")
                AppendReferenceArtifact(sb, "ExistingTotalLeftRef", plan.References.ExistingTotalLeftRef)
                AppendReferenceArtifact(sb, "ExistingTotalRightRef", plan.References.ExistingTotalRightRef)
                AppendReferenceArtifact(sb, "FoldOuterLeftRef", plan.References.FoldOuterLeftRef)
                AppendReferenceArtifact(sb, "FoldBodyLeftRef", plan.References.FoldBodyLeftRef)
                AppendReferenceArtifact(sb, "BodyTopRef", plan.References.BodyTopRef)
                AppendReferenceArtifact(sb, "BodyBottomRef", plan.References.BodyBottomRef)
                AppendReferenceArtifact(sb, "FoldTopRef", plan.References.FoldTopRef)
                AppendReferenceArtifact(sb, "FoldBottomRef", plan.References.FoldBottomRef)
                AppendReferenceArtifact(sb, "PatternLeftRef", plan.References.PatternLeftRef)
                AppendReferenceArtifact(sb, "PatternRightRef", plan.References.PatternRightRef)
                AppendReferenceArtifact(sb, "PatternTopRef", plan.References.PatternTopRef)
                AppendReferenceArtifact(sb, "PatternBottomRef", plan.References.PatternBottomRef)
                sb.AppendLine()
                sb.AppendLine("[HOLES]")
                For Each h In plan.Holes.OrderBy(Function(x) x.RowId).ThenBy(Function(x) x.ColumnId)
                    sb.AppendLine("idx=" & h.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                                  " row=" & h.RowId.ToString(CultureInfo.InvariantCulture) &
                                  " col=" & h.ColumnId.ToString(CultureInfo.InvariantCulture) &
                                  " diamGroup=" & h.DiameterGroupId.ToString(CultureInfo.InvariantCulture) &
                                  " raw=(" & Fmt(h.RawCenterX) & ";" & Fmt(h.RawCenterY) & ")" &
                                  " diameter=" & Fmt(h.RawDiameter))
                Next
                sb.AppendLine()
                sb.AppendLine("[DIMENSIONS]")
                For Each d In plan.PlannedDimensions
                    sb.AppendLine(d.Name & " type=" & d.DimType & " expected=" & Fmt(d.ExpectedValueRaw) &
                                  " from=" & d.FromRole & " to=" & d.ToRole &
                                  " rawFrom=(" & Fmt(d.FromRawX) & ";" & Fmt(d.FromRawY) & ")" &
                                  " rawTo=(" & Fmt(d.ToRawX) & ";" & Fmt(d.ToRawY) & ")" &
                                  " sheetFrom=(" & Fmt(d.FromSheetX) & ";" & Fmt(d.FromSheetY) & ")" &
                                  " sheetTo=(" & Fmt(d.ToSheetX) & ";" & Fmt(d.ToSheetY) & ")" &
                                  " placementSheet=(" & Fmt(d.PlacementSheetX) & ";" & Fmt(d.PlacementSheetY) & ")" &
                                  " insideSheet=" & d.InsideSheet.ToString() &
                                  " nearView=" & d.NearView.ToString() &
                                  " safe=" & d.SafeToDraw.ToString() &
                                  " guard=" & d.GuardMessage &
                                  " method=" & d.CreationMethod)
                Next
                sb.AppendLine()
                sb.AppendLine("[DIAMETER_DIMENSIONS]")
                For Each dia In plan.PlannedDiameterDimensions
                    sb.AppendLine(dia.Name &
                                  " target=" & If(dia.TargetHole Is Nothing, "", dia.TargetHole.CircleIndex.ToString(CultureInfo.InvariantCulture)) &
                                  " expected=" & Fmt(dia.ExpectedValueRaw) &
                                  " placeSheet=(" & Fmt(dia.PlacementSheetX) & ";" & Fmt(dia.PlacementSheetY) & ")" &
                                  " insideSheet=" & dia.InsideSheet.ToString() &
                                  " nearView=" & dia.NearView.ToString() &
                                  " safe=" & dia.SafeToDraw.ToString() &
                                  " guard=" & dia.GuardMessage)
                Next
                sb.AppendLine()
                sb.AppendLine("[ANNOTATIONS]")
                For Each a In plan.PlannedAnnotations
                    sb.AppendLine("text=" & a.Text & " target=" & If(a.TargetHole Is Nothing, "", a.TargetHole.CircleIndex.ToString(CultureInfo.InvariantCulture)) &
                                  " targetRaw=(" & Fmt(a.TargetRawX) & ";" & Fmt(a.TargetRawY) & ")" &
                                  " leaderTargetSheet=(" & Fmt(a.LeaderTargetSheetX) & ";" & Fmt(a.LeaderTargetSheetY) & ")" &
                                  " placeSheet=(" & Fmt(a.PlacementSheetX) & ";" & Fmt(a.PlacementSheetY) & ")" &
                                  " insideSheet=" & a.InsideSheet.ToString() &
                                  " nearView=" & a.NearView.ToString() &
                                  " safe=" & a.SafeToDraw.ToString() &
                                  " guard=" & a.GuardMessage)
                Next
                sb.AppendLine()
                sb.AppendLine("[CENTERLINES]")
                For Each c In plan.PlannedCenterlines
                    sb.AppendLine(c.Name &
                                  " rawStart=(" & Fmt(c.RawStartX) & ";" & Fmt(c.RawStartY) & ")" &
                                  " rawEnd=(" & Fmt(c.RawEndX) & ";" & Fmt(c.RawEndY) & ")" &
                                  " sheetStart=(" & Fmt(c.SheetStartX) & ";" & Fmt(c.SheetStartY) & ")" &
                                  " sheetEnd=(" & Fmt(c.SheetEndX) & ";" & Fmt(c.SheetEndY) & ")" &
                                  " insideSheet=" & c.InsideSheet.ToString() &
                                  " nearView=" & c.NearView.ToString() &
                                  " safe=" & c.SafeToDraw.ToString() &
                                  " guard=" & c.GuardMessage)
                Next
                sb.AppendLine()
                sb.AppendLine("[WARNINGS]")
                For Each w In plan.Warnings
                    sb.AppendLine(w)
                Next
                File.WriteAllText(planPath, sb.ToString(), Encoding.UTF8)
                plan.PlanArtifactPath = planPath
                Log("[DIMPATTERN][PLAN][ARTIFACT] path=" & planPath)
            Catch ex As Exception
                Log("[DIMPATTERN][PLAN][ARTIFACT][FAIL] message=" & OneLine(ex.Message))
            End Try
        End Sub

        Private Sub AppendReferenceArtifact(sb As StringBuilder, role As String, cand As PatternReferenceCandidate)
            If cand Is Nothing Then
                sb.AppendLine(role & " missing=True")
                Return
            End If
            sb.AppendLine(role &
                          " lineIdx=" & cand.LineIndex.ToString(CultureInfo.InvariantCulture) &
                          " orientation=" & cand.Orientation &
                          " rawCoordinate=" & Fmt(cand.RawCoordinate) &
                          " sheetCoordinate=" & Fmt(cand.SheetCoordinate) &
                          " rawLength=" & Fmt(cand.RawLength))
        End Sub

        Private Sub CreatePatternFromPlan(draftDoc As DraftDocument,
                                          viewInfo As DVGeom2ViewInfo,
                                          plan As HolePatternDimensionPlan,
                                          result As DimPatternResult)
            If plan Is Nothing Then
                result.FailedCount += 1
                Log("[DIMPATTERN][CREATE][FAIL] message=plan_missing")
                Return
            End If
            If Not plan.AllPlannedGeometrySafe Then
                result.FailedCount += 1
                Log("[DIMPATTERN][CREATE][BLOCKED] reason=planned_geometry_not_safe allPlannedGeometrySafe=False")
                Return
            End If
            Log("[DIMPATTERN][CREATE][UNBLOCKED] reason=probe_validated_aux_scaled_sheet_line")
            If plan.PatternType = HolePatternType.IrregularPattern OrElse plan.PatternType = HolePatternType.MixedPattern OrElse plan.PatternType = HolePatternType.NoHoles Then
                result.FailedCount += 1
                Log("[DIMPATTERN][FALLBACK] type=" & plan.PatternType.ToString() & " action=preview_only")
                Return
            End If
            If Not ApplyPatternDimensions Then
                result.FailedCount += 1
                Log("[DIMPATTERN][APPLY][BLOCKED] reason=ApplyPatternDimensions_False")
                Return
            End If

            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            If sheet Is Nothing Then
                result.FailedCount += 1
                Log("[DIMPATTERN][CREATE][FAIL] message=SheetObject missing")
                Return
            End If

            Try : sheet.Activate() : Catch : End Try
            Dim dims As Dimensions = Nothing
            Try
                dims = CType(sheet.Dimensions, Dimensions)
            Catch ex As Exception
                result.FailedCount += 1
                Log("[DIMPATTERN][CREATE][FAIL] message=Sheet.Dimensions " & OneLine(ex.Message))
                Return
            End Try

            Dim existingValues = LogExistingDimensions(sheet)
            ApplyExistingTotalRolesFromDimensions(plan, existingValues)
            LogReferenceRoles(plan)

            _patternDimensionStyle = ResolvePatternDimensionStyle(draftDoc, PreferredPatternDimensionStyleName)
            _patternDimensionColorSourceStyle = ResolvePatternDimensionStyle(draftDoc, PreferredPatternDimensionColorSourceStyleName)
            ApplyPatternDimensionsFromPlan(dims, viewInfo, plan, result)
            Try : draftDoc.UpdateAll(True) : Catch : End Try
        End Sub

        Private Sub ApplyPatternDimensionsFromPlan(dims As Dimensions,
                                                   viewInfo As DVGeom2ViewInfo,
                                                   plan As HolePatternDimensionPlan,
                                                   result As DimPatternResult)
            Log("[DIMPATTERN][APPLY][ENTER]")
            CleanDimPatternAuxLines(TryCast(If(viewInfo Is Nothing, Nothing, viewInfo.SheetObject), Sheet))
            Dim sheetForAxes As Sheet = TryCast(If(viewInfo Is Nothing, Nothing, viewInfo.SheetObject), Sheet)
            Dim axesOk As Integer = 0
            If sheetForAxes IsNot Nothing Then
                For Each cl In plan.PlannedCenterlines.Where(Function(c) c IsNot Nothing AndAlso c.SafeToDraw)
                    If TryCreatePlannedCenterline(sheetForAxes, cl) Then axesOk += 1
                Next
            End If
            result.AxisOk = axesOk > 0 OrElse plan.PlannedCenterlines.Count = 0
            Dim planned As Integer = 0
            Dim tried As Integer = 0
            Dim created As Integer = 0
            Dim kept As Integer = 0
            Dim deletedBadValue As Integer = 0
            Dim deletedBadRange As Integer = 0
            Dim blockedUnsafe As Integer = 0
            Dim failed As Integer = 0
            Dim yOkCount As Integer = 0
            Dim diameterOk As Integer = 0

            For Each pd In plan.PlannedDimensions.Where(Function(d) d IsNot Nothing AndAlso
                                                            Not String.Equals(d.DimType, "ExistingTotal", StringComparison.OrdinalIgnoreCase))
                planned += 1
                tried += 1
                If TryApplyPatternDistanceDimension(dims, viewInfo, pd, created, deletedBadValue, deletedBadRange, blockedUnsafe, failed) Then
                    kept += 1
                    If String.Equals(pd.DimType, "ChainX", StringComparison.OrdinalIgnoreCase) Then
                        result.ChainOk += 1
                    ElseIf String.Equals(pd.Name, "TopRowY", StringComparison.OrdinalIgnoreCase) OrElse
                           String.Equals(pd.DimType, "ChainY", StringComparison.OrdinalIgnoreCase) OrElse
                           String.Equals(pd.DimType, "YPosition", StringComparison.OrdinalIgnoreCase) Then
                        yOkCount += 1
                    End If
                End If
            Next

            For Each dia In plan.PlannedDiameterDimensions.Where(Function(d) d IsNot Nothing AndAlso d.SafeToDraw)
                planned += 1
                tried += 1
                If TryApplyDiameterDimension(dims, viewInfo, dia, created, deletedBadValue, deletedBadRange, failed) Then
                    kept += 1
                    diameterOk += 1
                End If
            Next

            Dim sheet As Sheet = TryCast(If(viewInfo Is Nothing, Nothing, viewInfo.SheetObject), Sheet)
            Dim notesOk As Integer = 0
            If sheet IsNot Nothing Then
                For Each ann In plan.PlannedAnnotations.Where(Function(a) a IsNot Nothing AndAlso a.SafeToDraw)
                    If TryCreatePlannedNote(sheet, ann) Then notesOk += 1
                Next
            End If

            result.YOk = yOkCount > 0
            result.NoteOk = notesOk > 0 OrElse plan.PlannedAnnotations.Count = 0
            result.FailedCount += failed + deletedBadValue + deletedBadRange + blockedUnsafe
            Log("[DIMPATTERN][APPLY][SUMMARY]" &
                " planned=" & planned.ToString(CultureInfo.InvariantCulture) &
                " tried=" & tried.ToString(CultureInfo.InvariantCulture) &
                " created=" & created.ToString(CultureInfo.InvariantCulture) &
                " kept=" & kept.ToString(CultureInfo.InvariantCulture) &
                " deletedBadValue=" & deletedBadValue.ToString(CultureInfo.InvariantCulture) &
                " deletedBadRange=" & deletedBadRange.ToString(CultureInfo.InvariantCulture) &
                " blockedUnsafe=" & blockedUnsafe.ToString(CultureInfo.InvariantCulture) &
                " failed=" & failed.ToString(CultureInfo.InvariantCulture) &
                " diameterOk=" & diameterOk.ToString(CultureInfo.InvariantCulture) &
                " notesOk=" & notesOk.ToString(CultureInfo.InvariantCulture) &
                " persistent=True")
        End Sub

        Private Function TryApplyDiameterDimension(dims As Dimensions,
                                                  viewInfo As DVGeom2ViewInfo,
                                                  dia As PlannedDiameterDimension,
                                                  ByRef created As Integer,
                                                  ByRef deletedBadValue As Integer,
                                                  ByRef deletedBadRange As Integer,
                                                  ByRef failed As Integer) As Boolean
            Dim d As Dimension = Nothing
            If dims Is Nothing OrElse viewInfo Is Nothing OrElse dia Is Nothing OrElse dia.TargetHole Is Nothing Then Return False
            Try
                Dim circleInfo = dia.TargetHole.SourceCircle
                If circleInfo Is Nothing OrElse circleInfo.SourceCircleObject Is Nothing Then
                    failed += 1
                    Log("[DIMPATTERN][APPLY][DIAM][FAIL] name=" & dia.Name & " reason=missing_source_circle")
                    Return False
                End If

                Dim refObj As Object = Nothing
                If Not TryGetDrawingViewGraphicReference(viewInfo, circleInfo.SourceCircleObject, refObj, dia.Name, "circle") Then
                    failed += 1
                    Return False
                End If

                Dim methodNames As String() = {"AddCircularDiameter", "AddRadialDiameter", "AddDiameter"}
                For Each methodName In methodNames
                    Log("[DIMPATTERN][APPLY][DIAM][TRY] name=" & dia.Name &
                        " method=" & methodName &
                        " circle=" & dia.TargetHole.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                        " expected=" & Fmt(dia.ExpectedValueRaw))
                    d = TryCreateDiameterByMethod(dims, methodName, refObj, dia)
                    If d Is Nothing Then Continue For

                    ApplyPatternDimensionVisualPolicy(d, dia.Name)
                    ApplyTrackDistance(d, ComputeDiameterTrackDistance(dia))
                    Dim value = ReadDimensionValue(d)
                    Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - dia.ExpectedValueRaw))
                    Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                    Dim relatedCount = ReadDimensionRelatedCountValue(d)
                    Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, dia.Name, dia.ExpectedValueRaw, "", requireSheetRange:=True)
                    If valueOk AndAlso relatedCount >= 1 AndAlso sheetSafe Then
                        created += 1
                        Log("[DIMPATTERN][APPLY][DIAM][OK] name=" & dia.Name &
                            " value=" & Fmt(value) &
                            " expected=" & Fmt(dia.ExpectedValueRaw) &
                            " diff=" & Fmt(diff) &
                            " method=" & methodName &
                            " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                            " sheetSafe=" & sheetSafe.ToString() &
                            " persistent=True")
                        Return True
                    End If

                    DeleteDimensionBestEffort(d)
                    d = Nothing
                    If Not valueOk Then
                        deletedBadValue += 1
                    Else
                        deletedBadRange += 1
                    End If
                    Log("[DIMPATTERN][APPLY][DIAM][REJECT] name=" & dia.Name &
                        " value=" & Fmt(value) &
                        " expected=" & Fmt(dia.ExpectedValueRaw) &
                        " diff=" & Fmt(diff) &
                        " method=" & methodName &
                        " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                        " sheetSafe=" & sheetSafe.ToString())
                Next

                failed += 1
                Log("[DIMPATTERN][APPLY][DIAM][FAIL] name=" & dia.Name & " reason=no_accepted_diameter_method")
                Return False
            Catch ex As Exception
                DeleteDimensionBestEffort(d)
                failed += 1
                Log("[DIMPATTERN][APPLY][DIAM][FAIL] name=" & If(dia Is Nothing, "", dia.Name) &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreateDiameterByMethod(dims As Dimensions,
                                                   methodName As String,
                                                   refObj As Object,
                                                   dia As PlannedDiameterDimension) As Dimension
            Try
                If String.Equals(methodName, "AddDiameter", StringComparison.OrdinalIgnoreCase) Then
                    Return TryCast(CallByName(dims, methodName, CallType.Method,
                                             refObj, dia.PlacementSheetX, dia.PlacementSheetY, 0.0R, False), Dimension)
                End If
                Return TryCast(CallByName(dims, methodName, CallType.Method, refObj), Dimension)
            Catch ex As Exception
                Log("[DIMPATTERN][APPLY][DIAM][METHOD_FAIL] name=" & If(dia Is Nothing, "", dia.Name) &
                    " method=" & methodName &
                    " message=" & OneLine(ex.Message))
                Return Nothing
            End Try
        End Function

        Private Function ComputeDiameterTrackDistance(dia As PlannedDiameterDimension) As Double
            If dia Is Nothing OrElse dia.TargetHole Is Nothing Then Return 0.012R
            Dim dx = dia.PlacementSheetX - dia.TargetHole.SheetCenterX
            Dim dy = dia.PlacementSheetY - dia.TargetHole.SheetCenterY
            Dim dist = Math.Sqrt(dx * dx + dy * dy)
            Return If(dist > 0.000001R, dist, 0.012R)
        End Function

        Private Function TryApplyPatternDistanceDimension(dims As Dimensions,
                                                          viewInfo As DVGeom2ViewInfo,
                                                          pd As PlannedDimension,
                                                          ByRef created As Integer,
                                                          ByRef deletedBadValue As Integer,
                                                          ByRef deletedBadRange As Integer,
                                                          ByRef blockedUnsafe As Integer,
                                                          ByRef failed As Integer) As Boolean
            Dim d As Dimension = Nothing
            Dim lineObj As Object = Nothing
            Try
                If pd Is Nothing Then
                    failed += 1
                    Log("[DIMPATTERN][APPLY][DIM][FAIL] name= reason=planned_dimension_missing")
                    Return False
                End If
                Dim sheet As Sheet = If(viewInfo Is Nothing, Nothing, TryCast(viewInfo.SheetObject, Sheet))
                If dims Is Nothing OrElse sheet Is Nothing OrElse viewInfo Is Nothing Then
                    failed += 1
                    Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & pd.Name & " reason=missing_dims_sheet_or_view")
                    Return False
                End If

                If TryApplyDirectViewReferenceDimension(dims, viewInfo, pd, created) Then
                    Return True
                End If

                failed += 1
                Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & pd.Name &
                    " reason=no_accepted_view_reference_dimension" &
                    " auxFallbackDisabled=True")
                Return False

                Dim scaleFactor As Double = 1.0R
                Dim sx1 As Double = 0.0R
                Dim sy1 As Double = 0.0R
                Dim sx2 As Double = 0.0R
                Dim sy2 As Double = 0.0R
                If Not TryBuildAuxScaledSheetLine(pd, viewInfo, scaleFactor, sx1, sy1, sx2, sy2) Then
                    blockedUnsafe += 1
                    Log("[DIMPATTERN][APPLY][DIM][BLOCKED_UNSAFE] name=" & pd.Name &
                        " method=AddLength(aux_scaled_sheet_line)" &
                        " reason=invalid_scaled_sheet_line")
                    Return False
                End If

                Dim preflightReason As String = ""
                If Not EstimatedAuxScaledLineSafe(viewInfo, pd, sx1, sy1, sx2, sy2, preflightReason) Then
                    blockedUnsafe += 1
                    Log("[DIMPATTERN][APPLY][DIM][BLOCKED_UNSAFE] name=" & pd.Name &
                        " method=AddLength(aux_scaled_sheet_line)" &
                        " reason=" & preflightReason &
                        " scaleFactor=" & Fmt(scaleFactor) &
                        " sheetFrom=(" & Fmt(sx1) & ";" & Fmt(sy1) & ")" &
                        " sheetTo=(" & Fmt(sx2) & ";" & Fmt(sy2) & ")" &
                        " expected=" & Fmt(pd.ExpectedValueRaw))
                    Return False
                End If

                Log("[DIMPATTERN][APPLY][DIM][TRY] name=" & pd.Name &
                    " method=AddLength(aux_scaled_sheet_line)" &
                    " scaleFactor=" & Fmt(scaleFactor) &
                    " sheetFrom=(" & Fmt(sx1) & ";" & Fmt(sy1) & ")" &
                    " sheetTo=(" & Fmt(sx2) & ";" & Fmt(sy2) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method, sx1, sy1, sx2, sy2)
                If lineObj Is Nothing Then
                    failed += 1
                    Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & pd.Name & " reason=aux_line_returned_nothing")
                    Return False
                End If
                Dim refObj As Object = lineObj
                Try : refObj = CallByName(lineObj, "Reference", CallType.Get) : Catch : End Try
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    failed += 1
                    DeleteObjectBestEffort(lineObj)
                    lineObj = Nothing
                    Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & pd.Name & " reason=addlength_returned_nothing")
                    Return False
                End If
                ApplyPatternDimensionVisualPolicy(d, pd.Name)
                If Not TryHideAuxLine(sheet, lineObj, pd.Name) Then
                    DeleteDimensionBestEffort(d)
                    DeleteObjectBestEffort(lineObj)
                    d = Nothing
                    lineObj = Nothing
                    failed += 1
                    Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & pd.Name & " reason=aux_line_hide_failed")
                    Return False
                End If
                created += 1

                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                If Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance Then
                    If viewInfo IsNot Nothing AndAlso Not CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True) Then
                        DeleteDimensionBestEffort(d)
                        DeleteObjectBestEffort(lineObj)
                        d = Nothing
                        lineObj = Nothing
                        deletedBadRange += 1
                        Log("[DIMPATTERN][APPLY][DIM][BAD_RANGE_DELETE] name=" & pd.Name &
                            " value=" & Fmt(value) &
                            " expected=" & Fmt(pd.ExpectedValueRaw) &
                            " diff=" & Fmt(diff) &
                            " reason=sheet_range_not_safe")
                        Return False
                    End If
                    Log("[DIMPATTERN][APPLY][DIM][OK] name=" & pd.Name &
                        " value=" & Fmt(value) &
                        " expected=" & Fmt(pd.ExpectedValueRaw) &
                        " diff=" & Fmt(diff) &
                        " method=AddLength(aux_scaled_sheet_line)" &
                        " auxLineHidden=True" &
                        " persistent=True")
                    Return True
                End If

                DeleteDimensionBestEffort(d)
                DeleteObjectBestEffort(lineObj)
                d = Nothing
                lineObj = Nothing
                deletedBadValue += 1
                Log("[DIMPATTERN][APPLY][DIM][BAD_VALUE_DELETE] name=" & pd.Name &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff))
                Return False
            Catch ex As Exception
                DeleteDimensionBestEffort(d)
                DeleteObjectBestEffort(lineObj)
                failed += 1
                Log("[DIMPATTERN][APPLY][DIM][FAIL] name=" & If(pd Is Nothing, "", pd.Name) &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryApplyDirectViewReferenceDimension(dims As Dimensions,
                                                             viewInfo As DVGeom2ViewInfo,
                                                             pd As PlannedDimension,
                                                             ByRef created As Integer) As Boolean
            If dims Is Nothing OrElse viewInfo Is Nothing OrElse pd Is Nothing Then Return False
            Dim obj1 As Object = Nothing
            Dim obj2 As Object = Nothing
            Dim ref1 As Object = Nothing
            Dim ref2 As Object = Nothing
            Dim kp1 As Boolean = False
            Dim kp2 As Boolean = False
            Dim x1 As Double = 0.0R
            Dim y1 As Double = 0.0R
            Dim x2 As Double = 0.0R
            Dim y2 As Double = 0.0R
            If Not ResolveViewReferenceEndpoint(pd, True, obj1, kp1, x1, y1) Then Return False
            If Not ResolveViewReferenceEndpoint(pd, False, obj2, kp2, x2, y2) Then Return False
            If Not TryGetDrawingViewGraphicReference(viewInfo, obj1, ref1, pd.Name, "from") Then Return False
            If Not TryGetDrawingViewGraphicReference(viewInfo, obj2, ref2, pd.Name, "to") Then Return False

            Dim preferredTrack As Double = ComputePreferredTrackDistance(pd, x2, y2)
            Dim attempts As New List(Of Tuple(Of Boolean, Boolean, String))()
            AddReferenceKeyPointAttempt(attempts, kp1, kp2, "resolved")
            If IsViewLineObject(obj1) Then AddReferenceKeyPointAttempt(attempts, True, kp2, "fromLineKpTrue")
            If IsViewLineObject(obj2) Then AddReferenceKeyPointAttempt(attempts, kp1, True, "toLineKpTrue")
            If IsViewLineObject(obj1) OrElse IsViewLineObject(obj2) Then
                AddReferenceKeyPointAttempt(attempts, True, True, "bothKpTrue")
                AddReferenceKeyPointAttempt(attempts, False, False, "bothKpFalse")
            End If

            For Each attempt In attempts
                Log("[DIMPATTERN][APPLY][DIM][TRY] name=" & pd.Name &
                    " method=AddDistanceBetweenObjects(view_reference_sheet)" &
                    " attempt=" & attempt.Item3 &
                    " fromType=" & If(obj1 Is Nothing, "Nothing", TypeName(obj1)) &
                    " toType=" & If(obj2 Is Nothing, "Nothing", TypeName(obj2)) &
                    " kp1=" & attempt.Item1.ToString() &
                    " kp2=" & attempt.Item2.ToString() &
                    " sheetFrom=(" & Fmt(x1) & ";" & Fmt(y1) & ")" &
                    " sheetTo=(" & Fmt(x2) & ";" & Fmt(y2) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                If TryCreateKeepViewReferenceDimension(dims, viewInfo, pd, ref1, ref2, x1, y1, x2, y2, attempt.Item1, attempt.Item2, preferredTrack, created) Then
                    Return True
                End If
            Next
            Return False
        End Function

        Private Sub AddReferenceKeyPointAttempt(attempts As List(Of Tuple(Of Boolean, Boolean, String)),
                                                kp1 As Boolean,
                                                kp2 As Boolean,
                                                name As String)
            If attempts Is Nothing Then Return
            If attempts.Any(Function(a) a.Item1 = kp1 AndAlso a.Item2 = kp2) Then Return
            attempts.Add(Tuple.Create(kp1, kp2, name))
        End Sub

        Private Function IsViewLineObject(obj As Object) As Boolean
            Return obj IsNot Nothing AndAlso TypeName(obj).IndexOf("Line", StringComparison.OrdinalIgnoreCase) >= 0
        End Function

        Private Function ComputePreferredTrackDistance(pd As PlannedDimension,
                                                       referenceSheetX As Double,
                                                       referenceSheetY As Double) As Double
            If pd Is Nothing Then Return 0.0R
            If String.Equals(pd.Orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                If IsHorizontalReferencePairDimension(pd) Then
                    Return referenceSheetX - pd.PlacementSheetX
                End If
                Return pd.PlacementSheetX - referenceSheetX
            End If
            Return pd.PlacementSheetY - referenceSheetY
        End Function

        Private Function IsHorizontalReferencePairDimension(pd As PlannedDimension) As Boolean
            If pd Is Nothing OrElse pd.SourceLines Is Nothing OrElse pd.SourceLines.Count < 2 Then Return False
            Return pd.SourceLines.
                Where(Function(s) s IsNot Nothing).
                Take(2).
                All(Function(s) String.Equals(s.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase))
        End Function

        Private Function ResolveViewReferenceEndpoint(pd As PlannedDimension,
                                                      isFrom As Boolean,
                                                      ByRef graphicObj As Object,
                                                      ByRef keyPoint As Boolean,
                                                      ByRef sheetX As Double,
                                                      ByRef sheetY As Double) As Boolean
            graphicObj = Nothing
            keyPoint = False
            sheetX = If(isFrom, pd.FromSheetX, pd.ToSheetX)
            sheetY = If(isFrom, pd.FromSheetY, pd.ToSheetY)
            Dim role = If(isFrom, pd.FromRole, pd.ToRole)
            Dim hole = ResolveSourceHoleForDirectDimension(pd, isFrom)
            If hole IsNot Nothing AndAlso hole.SourceCircle IsNot Nothing AndAlso hole.SourceCircle.SourceCircleObject IsNot Nothing Then
                graphicObj = hole.SourceCircle.SourceCircleObject
                keyPoint = True
                sheetX = hole.SheetCenterX
                sheetY = hole.SheetCenterY
                Return True
            End If
            Dim sourceLine = pd.SourceLines.FirstOrDefault(Function(l) l IsNot Nothing AndAlso
                (String.Equals(l.RoleCandidate, role, StringComparison.OrdinalIgnoreCase) OrElse
                 String.Equals(l.Orientation, role, StringComparison.OrdinalIgnoreCase)))
            If sourceLine Is Nothing AndAlso pd.SourceLines.Count = 1 Then sourceLine = pd.SourceLines(0)
            If sourceLine Is Nothing AndAlso pd.SourceLines.Count > 1 Then sourceLine = If(isFrom, pd.SourceLines(0), pd.SourceLines(pd.SourceLines.Count - 1))
            If sourceLine IsNot Nothing AndAlso sourceLine.Line IsNot Nothing AndAlso sourceLine.Line.SourceLineObject IsNot Nothing Then
                graphicObj = sourceLine.Line.SourceLineObject
                keyPoint = False
                Return True
            End If
            Return False
        End Function

        Private Function TryCreateKeepViewReferenceDimension(dims As Dimensions,
                                                            viewInfo As DVGeom2ViewInfo,
                                                            pd As PlannedDimension,
                                                            ref1 As Object,
                                                            ref2 As Object,
                                                            x1 As Double,
                                                            y1 As Double,
                                                            x2 As Double,
                                                            y2 As Double,
                                                            kp1 As Boolean,
                                                            kp2 As Boolean,
                                                            preferredTrack As Double,
                                                            ByRef created As Integer) As Boolean
            Dim d As Dimension = Nothing
            Try
                d = dims.AddDistanceBetweenObjects(ref1, x1, y1, 0.0R, kp1, ref2, x2, y2, 0.0R, kp2)
                If d Is Nothing Then Return False
                ApplyPatternDimensionVisualPolicy(d, pd.Name)
                ApplyTrackDistance(d, preferredTrack)
                Dim outsideOk = TryOrganizeDimensionOutsideBody(d, viewInfo, pd, preferredTrack)
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                Dim relatedCount = ReadDimensionRelatedCountValue(d)
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                If valueOk AndAlso relatedCount >= 2 AndAlso sheetSafe AndAlso outsideOk Then
                    created += 1
                    Log("[DIMPATTERN][APPLY][DIM][OK] name=" & pd.Name &
                        " value=" & Fmt(value) &
                        " expected=" & Fmt(pd.ExpectedValueRaw) &
                        " diff=" & Fmt(diff) &
                        " method=AddDistanceBetweenObjects(view_reference_sheet)" &
                        " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                        " sheetSafe=" & sheetSafe.ToString() &
                        " outsideBody=" & outsideOk.ToString() &
                        " persistent=True")
                    Return True
                End If
                DeleteDimensionBestEffort(d)
                d = Nothing
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_REJECT] name=" & pd.Name &
                    " method=AddDistanceBetweenObjects(view_reference_sheet)" &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " outsideBody=" & outsideOk.ToString())
                Return False
            Catch ex As Exception
                DeleteDimensionBestEffort(d)
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_FAIL] name=" & If(pd Is Nothing, "", pd.Name) &
                    " method=AddDistanceBetweenObjects(view_reference_sheet)" &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryApplyDirectDVCircleDimension(dims As Dimensions,
                                                        viewInfo As DVGeom2ViewInfo,
                                                        pd As PlannedDimension,
                                                        ByRef created As Integer) As Boolean
            If dims Is Nothing OrElse viewInfo Is Nothing OrElse pd Is Nothing Then Return False
            Dim h1 = ResolveSourceHoleForDirectDimension(pd, True)
            Dim h2 = ResolveSourceHoleForDirectDimension(pd, False)
            If h1 Is Nothing OrElse h2 Is Nothing Then Return False
            If h1.SourceCircle Is Nothing OrElse h2.SourceCircle Is Nothing Then Return False
            Dim obj1 = h1.SourceCircle.SourceCircleObject
            Dim obj2 = h2.SourceCircle.SourceCircleObject
            If obj1 Is Nothing OrElse obj2 Is Nothing Then Return False
            Dim ref1 As Object = Nothing
            Dim ref2 As Object = Nothing
            If Not TryGetDrawingViewGraphicReference(viewInfo, obj1, ref1, pd.Name, "from") Then Return False
            If Not TryGetDrawingViewGraphicReference(viewInfo, obj2, ref2, pd.Name, "to") Then Return False

            Dim preferredTrack As Double = ComputePreferredTrackDistance(pd, h2.SheetCenterX, h2.SheetCenterY)
            Dim attempt As New DistanceCoordinateAttempt With {
                .Name = "dvcircle_sheet",
                .X1 = h1.SheetCenterX,
                .Y1 = h1.SheetCenterY,
                .X2 = h2.SheetCenterX,
                .Y2 = h2.SheetCenterY
            }
            Log("[DIMPATTERN][APPLY][DIM][TRY] name=" & pd.Name &
                " method=AddDistanceBetweenObjects(dvcircle_sheet_kp)" &
                " fromCircle=" & h1.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                " toCircle=" & h2.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                " sheetFrom=(" & Fmt(attempt.X1) & ";" & Fmt(attempt.Y1) & ")" &
                " sheetTo=(" & Fmt(attempt.X2) & ";" & Fmt(attempt.Y2) & ")" &
                " expected=" & Fmt(pd.ExpectedValueRaw))
            Return TryCreateKeepDVCircleReferenceDimension(dims, viewInfo, pd, ref1, ref2, attempt, preferredTrack, created)
        End Function

        Private Function TryGetDrawingViewGraphicReference(viewInfo As DVGeom2ViewInfo,
                                                          graphicMember As Object,
                                                          ByRef referenceObj As Object,
                                                          dimName As String,
                                                          endpointName As String) As Boolean
            referenceObj = Nothing
            Dim dv As DrawingView = If(viewInfo Is Nothing, Nothing, TryCast(viewInfo.ViewObject, DrawingView))
            If dv Is Nothing OrElse graphicMember Is Nothing Then Return False
            Try
                referenceObj = CallByName(dv, "GetReferenceToGraphicMember2", CallType.Method, graphicMember)
            Catch
                Try
                    referenceObj = CallByName(dv, "GetReferenceToGraphicMember2", CallType.Get, graphicMember)
                Catch ex As Exception
                    Log("[DIMPATTERN][APPLY][DIM][REF_FAIL] name=" & dimName &
                        " endpoint=" & endpointName &
                        " method=GetReferenceToGraphicMember2" &
                        " message=" & OneLine(ex.Message))
                    Return False
                End Try
            End Try
            Log("[DIMPATTERN][APPLY][DIM][REF] name=" & dimName &
                " endpoint=" & endpointName &
                " graphicType=" & If(graphicMember Is Nothing, "Nothing", TypeName(graphicMember)) &
                " referenceType=" & If(referenceObj Is Nothing, "Nothing", TypeName(referenceObj)))
            Return referenceObj IsNot Nothing
        End Function

        Private Function TryCreateKeepDVCircleReferenceDimension(dims As Dimensions,
                                                                viewInfo As DVGeom2ViewInfo,
                                                                pd As PlannedDimension,
                                                                ref1 As Object,
                                                                ref2 As Object,
                                                                attempt As DistanceCoordinateAttempt,
                                                                preferredTrack As Double,
                                                                ByRef created As Integer) As Boolean
            Dim d As Dimension = Nothing
            Try
                d = dims.AddDistanceBetweenObjects(ref1, attempt.X1, attempt.Y1, 0.0R, True, ref2, attempt.X2, attempt.Y2, 0.0R, True)
                If d Is Nothing Then Return False
                ApplyPatternDimensionVisualPolicy(d, pd.Name)
                ApplyTrackDistance(d, preferredTrack)
                Dim outsideOk = TryOrganizeDimensionOutsideBody(d, viewInfo, pd, preferredTrack)
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                Dim relatedCount = ReadDimensionRelatedCountValue(d)
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                If valueOk AndAlso relatedCount >= 2 AndAlso sheetSafe AndAlso outsideOk Then
                    created += 1
                    Log("[DIMPATTERN][APPLY][DIM][OK] name=" & pd.Name &
                        " value=" & Fmt(value) &
                        " expected=" & Fmt(pd.ExpectedValueRaw) &
                        " diff=" & Fmt(diff) &
                        " method=AddDistanceBetweenObjects(dvcircle_reference_sheet_kp)" &
                        " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                        " sheetSafe=" & sheetSafe.ToString() &
                        " outsideBody=" & outsideOk.ToString() &
                        " keepReason=dvcircle_reference_sheet_range_safe" &
                        " persistent=True")
                    Return True
                End If
                DeleteDimensionBestEffort(d)
                d = Nothing
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_REJECT] name=" & pd.Name &
                    " method=AddDistanceBetweenObjects(dvcircle_reference_sheet_kp)" &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " related=" & relatedCount.ToString(CultureInfo.InvariantCulture) &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " outsideBody=" & outsideOk.ToString())
                Return False
            Catch ex As Exception
                DeleteDimensionBestEffort(d)
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_FAIL] name=" & If(pd Is Nothing, "", pd.Name) &
                    " method=AddDistanceBetweenObjects(dvcircle_reference_sheet_kp)" &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function DirectDVCircleRawRangeSafe(dimObj As Dimension,
                                                   viewInfo As DVGeom2ViewInfo,
                                                   name As String,
                                                   expected As Double,
                                                   orientation As String) As Boolean
            If dimObj Is Nothing OrElse viewInfo Is Nothing Then Return False
            Try
                Dim x1 As Double = 0.0R, y1 As Double = 0.0R, x2 As Double = 0.0R, y2 As Double = 0.0R
                dimObj.Range(x1, y1, x2, y2)
                Dim minX = Math.Min(x1, x2)
                Dim maxX = Math.Max(x1, x2)
                Dim minY = Math.Min(y1, y2)
                Dim maxY = Math.Max(y1, y2)
                Dim width = maxX - minX
                Dim height = maxY - minY
                Dim insideRawEnvelope As Boolean = False
                If viewInfo.RawMinX.HasValue AndAlso viewInfo.RawMaxX.HasValue AndAlso viewInfo.RawMinY.HasValue AndAlso viewInfo.RawMaxY.HasValue Then
                    Dim mx As Double = Math.Max((viewInfo.RawMaxX.Value - viewInfo.RawMinX.Value) * 0.45R, 0.08R)
                    Dim my As Double = Math.Max((viewInfo.RawMaxY.Value - viewInfo.RawMinY.Value) * 0.8R, 0.06R)
                    insideRawEnvelope = minX >= viewInfo.RawMinX.Value - mx AndAlso maxX <= viewInfo.RawMaxX.Value + mx AndAlso
                                        minY >= viewInfo.RawMinY.Value - my AndAlso maxY <= viewInfo.RawMaxY.Value + my
                End If
                Dim shapeLoose As Boolean = True
                If Not Double.IsNaN(expected) AndAlso expected > 0.0R Then
                    If String.Equals(orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                        shapeLoose = width <= Math.Max(expected + 0.15R, expected * 1.4R) AndAlso height <= Math.Max(0.14R, expected * 0.5R)
                    ElseIf String.Equals(orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                        shapeLoose = height <= Math.Max(expected + 0.15R, expected * 1.4R) AndAlso width <= Math.Max(0.14R, expected * 0.5R)
                    End If
                End If
                Dim ok = insideRawEnvelope AndAlso shapeLoose
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_RANGE] name=" & name &
                    " range=(" & Fmt(minX) & ";" & Fmt(minY) & ")-(" & Fmt(maxX) & ";" & Fmt(maxY) & ")" &
                    " width=" & Fmt(width) &
                    " height=" & Fmt(height) &
                    " insideRawEnvelope=" & insideRawEnvelope.ToString() &
                    " shapeLoose=" & shapeLoose.ToString() &
                    " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMPATTERN][APPLY][DIM][DIRECT_RANGE_FAIL] name=" & name & " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function ResolveSourceHoleForDirectDimension(pd As PlannedDimension, isFrom As Boolean) As HoleInfo
            If pd Is Nothing Then Return Nothing
            Dim role = If(isFrom, pd.FromRole, pd.ToRole)
            If role IsNot Nothing AndAlso role.StartsWith("Hole", StringComparison.OrdinalIgnoreCase) Then
                Dim idx As Integer
                If Integer.TryParse(role.Substring(4), idx) Then
                    Return pd.SourceHoles.FirstOrDefault(Function(h) h IsNot Nothing AndAlso h.CircleIndex = idx)
                End If
            End If
            If role IsNot Nothing AndAlso (role.StartsWith("Row", StringComparison.OrdinalIgnoreCase) OrElse role.StartsWith("Column", StringComparison.OrdinalIgnoreCase)) Then
                If pd.SourceHoles.Count = 1 Then Return pd.SourceHoles(0)
                If pd.SourceHoles.Count >= 2 Then Return If(isFrom, pd.SourceHoles(0), pd.SourceHoles(1))
            End If
            Return Nothing
        End Function

        Private Function TryBuildAuxScaledSheetLine(pd As PlannedDimension,
                                                    viewInfo As DVGeom2ViewInfo,
                                                    ByRef scaleFactor As Double,
                                                    ByRef sx1 As Double,
                                                    ByRef sy1 As Double,
                                                    ByRef sx2 As Double,
                                                    ByRef sy2 As Double) As Boolean
            If pd Is Nothing OrElse viewInfo Is Nothing Then Return False
            scaleFactor = ReadViewScaleFactor(viewInfo)
            If Double.IsNaN(scaleFactor) OrElse scaleFactor <= 0.0R Then scaleFactor = 1.0R
            Dim factor As Double = 1.0R / scaleFactor
            sx1 = pd.FromSheetX
            sy1 = pd.FromSheetY
            sx2 = sx1 + (pd.ToSheetX - pd.FromSheetX) * factor
            sy2 = sy1 + (pd.ToSheetY - pd.FromSheetY) * factor
            Dim dx = sx2 - sx1
            Dim dy = sy2 - sy1
            Return Math.Sqrt(dx * dx + dy * dy) > 0.000001R
        End Function

        Private Function EstimatedAuxScaledLineSafe(viewInfo As DVGeom2ViewInfo,
                                                    pd As PlannedDimension,
                                                    sx1 As Double,
                                                    sy1 As Double,
                                                    sx2 As Double,
                                                    sy2 As Double,
                                                    ByRef reason As String) As Boolean
            reason = "unknown"
            If viewInfo Is Nothing OrElse pd Is Nothing Then
                reason = "missing_view_or_dimension"
                Return False
            End If
            If Not viewInfo.SheetMinX.HasValue OrElse Not viewInfo.SheetMaxX.HasValue OrElse Not viewInfo.SheetMinY.HasValue OrElse Not viewInfo.SheetMaxY.HasValue Then
                reason = "sheet_bounds_missing"
                Return False
            End If

            Dim minX = Math.Min(sx1, sx2)
            Dim maxX = Math.Max(sx1, sx2)
            Dim minY = Math.Min(sy1, sy2)
            Dim maxY = Math.Max(sy1, sy2)
            Dim width = maxX - minX
            Dim height = maxY - minY

            Dim mx As Double = Math.Max((viewInfo.SheetMaxX.Value - viewInfo.SheetMinX.Value) * 0.75R, 0.04R)
            Dim my As Double = Math.Max((viewInfo.SheetMaxY.Value - viewInfo.SheetMinY.Value) * 1.5R, 0.04R)
            Dim sheetSafe = minX >= viewInfo.SheetMinX.Value - mx AndAlso maxX <= viewInfo.SheetMaxX.Value + mx AndAlso
                            minY >= viewInfo.SheetMinY.Value - my AndAlso maxY <= viewInfo.SheetMaxY.Value + my AndAlso
                            width <= Math.Max(viewInfo.SheetMaxX.Value - viewInfo.SheetMinX.Value, 0.001R) * 3.0R AndAlso
                            height <= Math.Max(viewInfo.SheetMaxY.Value - viewInfo.SheetMinY.Value, 0.001R) * 5.0R
            If Not sheetSafe Then
                reason = "estimated_sheet_range_not_safe"
                Return False
            End If

            Dim shapeSafe As Boolean = True
            If pd.ExpectedValueRaw > 0.0R Then
                If String.Equals(pd.Orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                    shapeSafe = width <= Math.Max(pd.ExpectedValueRaw + 0.08R, pd.ExpectedValueRaw * 1.25R) AndAlso
                                height <= Math.Max(0.12R, pd.ExpectedValueRaw * 2.0R)
                ElseIf String.Equals(pd.Orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                    shapeSafe = height <= Math.Max(pd.ExpectedValueRaw + 0.08R, pd.ExpectedValueRaw * 1.5R) AndAlso
                                width <= Math.Max(0.08R, pd.ExpectedValueRaw * 2.0R)
                End If
            End If
            If Not shapeSafe Then
                reason = "estimated_shape_not_safe"
                Return False
            End If

            Log("[DIMPATTERN][APPLY][DIM][PREFLIGHT_OK] name=" & pd.Name &
                " method=AddLength(aux_scaled_sheet_line)" &
                " range=(" & Fmt(minX) & ";" & Fmt(minY) & ")-(" & Fmt(maxX) & ";" & Fmt(maxY) & ")" &
                " width=" & Fmt(width) &
                " height=" & Fmt(height))
            reason = "ok"
            Return True
        End Function

        Private Function TryHideAuxLine(sheet As Sheet, aux As Object, name As String) As Boolean
            If aux Is Nothing Then Return False
            Try
                CallByName(aux, "Visible", CallType.Let, False)
                Log("[DIMPATTERN][APPLY][AUX][HIDE] name=" & name & " property=Visible value=False")
                Return True
            Catch ex As Exception
                Log("[DIMPATTERN][APPLY][AUX][HIDE_WARN] name=" & name & " property=Visible message=" & OneLine(ex.Message))
            End Try
            If TryMoveAuxLineToHiddenLayer(sheet, aux, name) Then Return True
            Log("[DIMPATTERN][APPLY][AUX][HIDE_FAIL] name=" & name & " reason=no_hidden_layer_route")
            Return False
        End Function

        Private Function TryMoveAuxLineToHiddenLayer(sheet As Sheet, aux As Object, name As String) As Boolean
            If sheet Is Nothing OrElse aux Is Nothing Then Return False
            Dim layerObj As Object = Nothing
            Dim layerName As String = ""
            Dim existingHiddenName As Boolean = False
            Try
                Dim layers As Object = CallByName(sheet, "Layers", CallType.Get)
                If layers Is Nothing Then Return False
                Dim count As Integer = CInt(CallByName(layers, "Count", CallType.Get))
                For i As Integer = 1 To count
                    Dim candidate As Object = Nothing
                    Try : candidate = CallByName(layers, "Item", CallType.Method, i) : Catch : candidate = Nothing : End Try
                    If candidate Is Nothing Then Continue For
                    Dim candidateName = Convert.ToString(CallByName(candidate, "Name", CallType.Get), CultureInfo.InvariantCulture)
                    Dim normalizedName = If(candidateName, "").ToLowerInvariant()
                    If normalizedName.Contains("dimpattern_aux_dim_ref") OrElse
                       normalizedName.Contains("aux_dim_ref") OrElse
                       normalizedName.Contains("dim_support") OrElse
                       normalizedName.Contains("no_plot") OrElse
                       normalizedName.Contains("hidden") Then
                        layerObj = candidate
                        layerName = candidateName
                        existingHiddenName = True
                        Exit For
                    End If
                Next
                If layerObj Is Nothing Then
                    layerName = "DIMPATTERN_AUX_DIM_REF"
                    layerObj = CallByName(layers, "Add", CallType.Method, layerName)
                End If
            Catch ex As Exception
                Log("[DIMPATTERN][APPLY][AUX][LAYER_FAIL] name=" & name & " message=" & OneLine(ex.Message))
                Return False
            End Try

            If layerObj Is Nothing Then Return False
            Dim layerHidden = TrySetLayerHidden(layerObj, name, layerName)
            Dim appliedRoute As String = ""
            If TryApplyAuxLayer(aux, layerObj, layerName, name, appliedRoute) Then
                Log("[DIMPATTERN][APPLY][AUX][HIDE] name=" & name &
                    " route=" & appliedRoute &
                    " layer=" & layerName &
                    " layerHidden=" & layerHidden.ToString() &
                    " existingHiddenName=" & existingHiddenName.ToString())
                Return layerHidden OrElse existingHiddenName
            Else
                Log("[DIMPATTERN][APPLY][AUX][LAYER_APPLY_FAIL] name=" & name & " layer=" & layerName & " reason=all_layer_assignment_routes_failed")
                Return False
            End If
        End Function

        Private Function TryApplyAuxLayer(aux As Object,
                                          layerObj As Object,
                                          layerName As String,
                                          dimName As String,
                                          ByRef appliedRoute As String) As Boolean
            appliedRoute = ""
            If aux Is Nothing Then Return False
            If layerObj IsNot Nothing Then
                Try
                    CallByName(aux, "Layer", CallType.Set, layerObj)
                    appliedRoute = "Layer(SetObject)"
                    Return True
                Catch ex As Exception
                    Log("[DIMPATTERN][APPLY][AUX][LAYER_ROUTE_FAIL] name=" & dimName & " route=Layer(SetObject) message=" & OneLine(ex.Message))
                End Try
                Try
                    CallByName(aux, "Layer", CallType.Let, layerObj)
                    appliedRoute = "Layer(LetObject)"
                    Return True
                Catch ex As Exception
                    Log("[DIMPATTERN][APPLY][AUX][LAYER_ROUTE_FAIL] name=" & dimName & " route=Layer(LetObject) message=" & OneLine(ex.Message))
                End Try
            End If
            If Not String.IsNullOrWhiteSpace(layerName) Then
                Try
                    CallByName(aux, "Layer", CallType.Let, layerName)
                    appliedRoute = "Layer(LetName)"
                    Return True
                Catch ex As Exception
                    Log("[DIMPATTERN][APPLY][AUX][LAYER_ROUTE_FAIL] name=" & dimName & " route=Layer(LetName) message=" & OneLine(ex.Message))
                End Try
                Try
                    CallByName(aux, "LayerName", CallType.Let, layerName)
                    appliedRoute = "LayerName(LetName)"
                    Return True
                Catch ex As Exception
                    Log("[DIMPATTERN][APPLY][AUX][LAYER_ROUTE_FAIL] name=" & dimName & " route=LayerName(LetName) message=" & OneLine(ex.Message))
                End Try
            End If
            Return False
        End Function

        Private Function TrySetLayerHidden(layerObj As Object, dimName As String, layerName As String) As Boolean
            If layerObj Is Nothing Then Return False
            Dim ok As Boolean = False
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Visible", False) OrElse ok
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Displayed", False) OrElse ok
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Display", False) OrElse ok
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Show", False) OrElse ok
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Printable", False) OrElse ok
            ok = TrySetLayerBoolean(layerObj, dimName, layerName, "Print", False) OrElse ok
            Return ok
        End Function

        Private Function TrySetLayerBoolean(layerObj As Object, dimName As String, layerName As String, propName As String, value As Boolean) As Boolean
            Try
                CallByName(layerObj, propName, CallType.Let, value)
                Log("[DIMPATTERN][APPLY][AUX][LAYER_SET] name=" & dimName &
                    " layer=" & layerName &
                    " property=" & propName &
                    " value=" & value.ToString())
                Return True
            Catch
                Return False
            End Try
        End Function

        Private Sub DeleteObjectBestEffort(obj As Object)
            If obj Is Nothing Then Return
            Try
                CallByName(obj, "Delete", CallType.Method)
            Catch
            End Try
        End Sub

        Private Function ResolvePatternDimensionStyle(draftDoc As DraftDocument, requestedStyleName As String) As Object
            If draftDoc Is Nothing Then Return Nothing
            Try
                Dim styles As DimensionStyles = TryCast(draftDoc.DimensionStyles, DimensionStyles)
                If styles Is Nothing Then
                    Log("[DIMPATTERN][STYLE][RESOLVE] requested=" & requestedStyleName & " found=False reason=no_dimension_styles")
                    Return Nothing
                End If
                Dim count As Integer = styles.Count
                For i As Integer = 1 To count
                    Try
                        Dim styleObj As Object = styles.Item(i)
                        Dim name As String = Convert.ToString(CallByName(styleObj, "Name", CallType.Get), CultureInfo.InvariantCulture)
                        If String.Equals(NormalizeStyleName(name), NormalizeStyleName(requestedStyleName), StringComparison.OrdinalIgnoreCase) Then
                            Log("[DIMPATTERN][STYLE][RESOLVE] requested=" & requestedStyleName & " found=True actual=" & name & " type=" & TypeName(styleObj))
                            Return styleObj
                        End If
                    Catch
                    End Try
                Next
                Log("[DIMPATTERN][STYLE][RESOLVE] requested=" & requestedStyleName & " found=False")
            Catch ex As Exception
                Log("[DIMPATTERN][STYLE][RESOLVE] requested=" & requestedStyleName & " found=False message=" & OneLine(ex.Message))
            End Try
            Return Nothing
        End Function

        Private Sub TryCopyPatternColorStyle(sourceStyle As Object, targetStyle As Object)
            If sourceStyle Is Nothing OrElse targetStyle Is Nothing Then
                Log("[DIMPATTERN][STYLE][COLOR_SOURCE] source=" & PreferredPatternDimensionColorSourceStyleName &
                    " target=" & PreferredPatternDimensionStyleName &
                    " copied=False reason=missing_style")
                Return
            End If
            Dim copied As Integer = 0
            For Each propName In PatternColorPropertyNames()
                Try
                    Dim value = CallByName(sourceStyle, propName, CallType.Get)
                    CallByName(targetStyle, propName, CallType.Let, value)
                    copied += 1
                    Log("[DIMPATTERN][STYLE][COLOR_COPY] property=" & propName & " source=" & PreferredPatternDimensionColorSourceStyleName & " target=" & PreferredPatternDimensionStyleName & " ok=True")
                Catch
                End Try
            Next
            Log("[DIMPATTERN][STYLE][COLOR_SOURCE] source=" & PreferredPatternDimensionColorSourceStyleName &
                " target=" & PreferredPatternDimensionStyleName &
                " copied=" & copied.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub ApplyPatternDimensionVisualPolicy(dimObj As Dimension, dimName As String)
            If dimObj Is Nothing Then Return
            Dim styleOk As Boolean = False
            If _patternDimensionStyle IsNot Nothing Then
                Try
                    CallByName(dimObj, "Style", CallType.Let, _patternDimensionStyle)
                    Dim finalStyle = ReadAppliedDimensionStyleName(dimObj)
                    styleOk = String.Equals(NormalizeStyleName(finalStyle), NormalizeStyleName(PreferredPatternDimensionStyleName), StringComparison.OrdinalIgnoreCase)
                    Log("[DIMPATTERN][STYLE][FINAL] name=" & dimName & " final=" & finalStyle)
                Catch ex As Exception
                    Log("[DIMPATTERN][STYLE][WARN] name=" & dimName & " route=Dimension.Style=DimStyle message=" & OneLine(ex.Message))
                    styleOk = False
                End Try
            End If

            Dim colorOk As Boolean = False
            If _patternDimensionColorSourceStyle IsNot Nothing Then
                colorOk = TryApplyDimensionStyleColorsFromSource(dimObj, dimName)
            End If
            For Each propName In PatternColorPropertyNames()
                If colorOk Then Exit For
                Try
                    CallByName(dimObj, propName, CallType.Let, PreferredPatternDimensionColor)
                    colorOk = True
                    Log("[DIMPATTERN][STYLE][COLOR] name=" & dimName & " property=" & propName & " value=blue ok=True")
                    Exit For
                Catch
                End Try
            Next
            Log("[DIMPATTERN][STYLE][APPLY] name=" & dimName &
                " requested=" & PreferredPatternDimensionStyleName &
                " styleOk=" & styleOk.ToString() &
                " colorBlueOk=" & colorOk.ToString())
        End Sub

        Private Function PatternColorPropertyNames() As String()
            Return New String() {
                "DrivingColor",
                "DrivenColor",
                "ErrorColor",
                "Color",
                "LineColor",
                "TextColor",
                "ForeColor",
                "ObjectColor",
                "DimensionLineColor",
                "ExtensionLineColor",
                "ProjectionLineColor",
                "WitnessLineColor",
                "TerminatorColor",
                "LeaderLineColor",
                "FontColor"
            }
        End Function

        Private Function TryApplyDimensionStyleColorsFromSource(dimObj As Dimension, dimName As String) As Boolean
            If dimObj Is Nothing OrElse _patternDimensionColorSourceStyle Is Nothing Then Return False
            Dim targetStyle As Object = Nothing
            Try : targetStyle = dimObj.Style : Catch : targetStyle = Nothing : End Try
            If targetStyle Is Nothing Then targetStyle = dimObj
            Dim copied As Integer = 0
            For Each propName In PatternColorPropertyNames()
                Try
                    Dim value = CallByName(_patternDimensionColorSourceStyle, propName, CallType.Get)
                    CallByName(targetStyle, propName, CallType.Let, value)
                    copied += 1
                    Log("[DIMPATTERN][STYLE][COLOR] name=" & dimName &
                        " property=" & propName &
                        " source=" & PreferredPatternDimensionColorSourceStyleName &
                        " target=dimension_dimstyle ok=True")
                Catch
                End Try
            Next
            Return copied > 0
        End Function

        Private Function ReadAppliedDimensionStyleName(dimObj As Dimension) As String
            If dimObj Is Nothing Then Return ""
            Try
                Dim st As Object = dimObj.Style
                If st IsNot Nothing Then Return Convert.ToString(CallByName(st, "Name", CallType.Get), CultureInfo.InvariantCulture)
            Catch
            End Try
            Try
                Return Convert.ToString(CallByName(dimObj, "StyleName", CallType.Get), CultureInfo.InvariantCulture)
            Catch
            End Try
            Return ""
        End Function

        Private Function NormalizeStyleName(value As String) As String
            If String.IsNullOrWhiteSpace(value) Then Return ""
            Dim t = value.Trim().Replace(ChrW(&HA0), " ").Replace("."c, ","c)
            Do While t.Contains("  ")
                t = t.Replace("  ", " ")
            Loop
            Return t
        End Function

        Private Sub CleanDimPatternAuxLines(sheet As Sheet)
            If sheet Is Nothing Then Return
            Const auxLayerName As String = "DIMPATTERN_AUX_DIM_REF"
            Dim deleted As Integer = 0
            Try
                Dim linesObj As Object = sheet.Lines2d
                If linesObj Is Nothing Then Return
                Dim count As Integer = 0
                Try : count = CInt(CallByName(linesObj, "Count", CallType.Get)) : Catch : count = 0 : End Try
                For i As Integer = count To 1 Step -1
                    Try
                        Dim lineObj As Object = CallByName(linesObj, "Item", CallType.Get, i)
                        If String.Equals(ReadObjectLayerName(lineObj), auxLayerName, StringComparison.OrdinalIgnoreCase) Then
                            DeleteObjectBestEffort(lineObj)
                            deleted += 1
                        End If
                    Catch
                    End Try
                Next
                If deleted > 0 Then Log("[DIMPATTERN][APPLY][AUX][CLEANUP] layer=" & auxLayerName & " deleted=" & deleted.ToString(CultureInfo.InvariantCulture))
            Catch ex As Exception
                Log("[DIMPATTERN][APPLY][AUX][CLEANUP_FAIL] message=" & OneLine(ex.Message))
            End Try
        End Sub

        Private Function ReadObjectLayerName(obj As Object) As String
            If obj Is Nothing Then Return ""
            Try
                Dim layerObj As Object = CallByName(obj, "Layer", CallType.Get)
                If layerObj IsNot Nothing Then
                    Dim layerName As String = ""
                    Try : layerName = Convert.ToString(CallByName(layerObj, "Name", CallType.Get), CultureInfo.InvariantCulture) : Catch : End Try
                    If Not String.IsNullOrWhiteSpace(layerName) Then Return layerName
                    Try : Return Convert.ToString(layerObj, CultureInfo.InvariantCulture) : Catch : End Try
                End If
            Catch
            End Try
            Try
                Return Convert.ToString(CallByName(obj, "LayerName", CallType.Get), CultureInfo.InvariantCulture)
            Catch
                Return ""
            End Try
        End Function

        Private Function ResolveApplySourceObject(pd As PlannedDimension, isFrom As Boolean) As Object
            If pd Is Nothing Then Return Nothing
            Dim role = If(isFrom, pd.FromRole, pd.ToRole)
            If role IsNot Nothing AndAlso role.StartsWith("Hole", StringComparison.OrdinalIgnoreCase) Then
                Dim hole = pd.SourceHoles.FirstOrDefault(Function(h) h IsNot Nothing AndAlso String.Equals("Hole" & h.CircleIndex.ToString(CultureInfo.InvariantCulture), role, StringComparison.OrdinalIgnoreCase))
                If hole IsNot Nothing AndAlso hole.SourceCircle IsNot Nothing Then Return hole.SourceCircle.SourceCircleObject
            End If
            Dim sourceLine = pd.SourceLines.FirstOrDefault(Function(l) l IsNot Nothing AndAlso
                (String.Equals(l.RoleCandidate, role, StringComparison.OrdinalIgnoreCase) OrElse String.Equals(l.Orientation, role, StringComparison.OrdinalIgnoreCase)))
            If sourceLine IsNot Nothing AndAlso sourceLine.Line IsNot Nothing Then Return sourceLine.Line.SourceLineObject
            If pd.SourceLines.Count = 1 AndAlso pd.SourceLines(0).Line IsNot Nothing Then Return pd.SourceLines(0).Line.SourceLineObject
            Return Nothing
        End Function

        Private Function LogExistingDimensions(sheet As Sheet) As List(Of Double)
            Dim values As New List(Of Double)()
            Try
                Dim dimsObj As Object = sheet.Dimensions
                Dim count As Integer = 0
                Try : count = CInt(CallByName(dimsObj, "Count", CallType.Get)) : Catch : End Try
                Log("[DIMPATTERN][EXISTING_DIMS] count=" & count.ToString(CultureInfo.InvariantCulture))
                For i As Integer = 1 To count
                    Try
                        Dim dimObj As Object = CallByName(dimsObj, "Item", CallType.Get, i)
                        Dim value = ReadDimensionValueObject(dimObj)
                        If Not Double.IsNaN(value) Then values.Add(value)
                    Catch
                    End Try
                Next
            Catch ex As Exception
                Log("[DIMPATTERN][EXISTING_DIMS] count=0 message=" & OneLine(ex.Message))
            End Try

            If values.Any(Function(v) Math.Abs(v - 0.903R) <= ValueTolerance) Then Log("[DIMPATTERN][EXISTING_DIM][KEEP] value=0.903")
            If values.Any(Function(v) Math.Abs(v - 0.357R) <= ValueTolerance) Then Log("[DIMPATTERN][EXISTING_DIM][KEEP] value=0.357")
            Return values
        End Function

        Private Sub ApplyExistingTotalRolesFromDimensions(plan As HolePatternDimensionPlan, existingValues As List(Of Double))
            If plan Is Nothing OrElse plan.References Is Nothing Then Return
            Dim horizontalTotal = existingValues.Where(Function(v) v > 0.2R).OrderByDescending(Function(v) v).FirstOrDefault()
            If horizontalTotal > 0.0R AndAlso plan.References.PatternRightRef IsNot Nothing AndAlso plan.References.VerticalCandidates.Count > 0 Then
                Dim expectedLeft = plan.References.PatternRightRef.RawCoordinate - horizontalTotal
                plan.References.ExistingTotalLeftRef = plan.References.VerticalCandidates.OrderBy(Function(c) Math.Abs(c.RawCoordinate - expectedLeft)).FirstOrDefault()
                plan.References.ExistingTotalRightRef = plan.References.PatternRightRef
            End If
            If plan.References.ExistingTotalLeftRef Is Nothing Then plan.References.ExistingTotalLeftRef = plan.References.TotalLeftRef
            If plan.References.ExistingTotalRightRef Is Nothing Then plan.References.ExistingTotalRightRef = plan.References.TotalRightRef
            If plan.References.ExistingTotalTopRef Is Nothing Then plan.References.ExistingTotalTopRef = plan.References.TotalTopRef
            If plan.References.ExistingTotalBottomRef Is Nothing Then plan.References.ExistingTotalBottomRef = plan.References.TotalBottomRef
        End Sub

        Private Sub LogReferenceRoles(plan As HolePatternDimensionPlan)
            LogRoleCoordinate("FoldOuterLeftRef", plan.References.FoldOuterLeftRef)
            LogRoleCoordinate("ExistingTotalLeftRef", plan.References.ExistingTotalLeftRef)
            LogRoleCoordinate("PatternLeftRef", plan.References.PatternLeftRef)
            LogRoleCoordinate("PatternRightRef", plan.References.PatternRightRef)
            LogRoleCoordinate("PatternTopRef", plan.References.PatternTopRef)
            Dim topRow = plan.Rows.OrderByDescending(Function(r) r.RawY).FirstOrDefault()
            If topRow IsNot Nothing Then Log("[DIMPATTERN][REF][ROLE] role=TopRowY y=" & Fmt(topRow.RawY))
            Log("[DIMPATTERN][REF][ROLE] role=SymmetryAxisY y=" & Fmt(plan.Symmetry.AxisY))
        End Sub

        Private Sub LogRoleCoordinate(role As String, cand As PatternReferenceCandidate)
            If cand Is Nothing Then
                Log("[DIMPATTERN][REF][ROLE] role=" & role & " value=missing")
                Return
            End If
            If String.Equals(cand.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase) Then
                Log("[DIMPATTERN][REF][ROLE] role=" & role & " y=" & Fmt(cand.RawCoordinate))
            Else
                Log("[DIMPATTERN][REF][ROLE] role=" & role & " x=" & Fmt(cand.RawCoordinate))
            End If
        End Sub

        Private Function TryCreatePlannedCenterline(sheet As Sheet, cl As PlannedCenterline) As Boolean
            If sheet Is Nothing OrElse cl Is Nothing OrElse Not cl.SafeToDraw Then Return False
            Dim lineObj As Object = Nothing
            Try
                Log("[DIMPATTERN][AXISLINE][TRY] name=" & cl.Name & " method=Sheet.Lines2d.AddBy2Points")
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method,
                                     cl.SheetStartX, cl.SheetStartY, cl.SheetEndX, cl.SheetEndY)
                If lineObj Is Nothing Then
                    Log("[DIMPATTERN][AXISLINE][FAIL] name=" & cl.Name & " reason=returned_nothing")
                    Return False
                End If
                Try : CallByName(lineObj, "StyleName", CallType.Let, cl.Style) : Catch : End Try
                Try : CallByName(lineObj, "Style", CallType.Let, cl.Style) : Catch : End Try
                Try : CallByName(lineObj, "Color", CallType.Let, PreferredPatternDimensionColor) : Catch : End Try
                Try : CallByName(lineObj, "LineColor", CallType.Let, PreferredPatternDimensionColor) : Catch : End Try
                Log("[DIMPATTERN][AXISLINE][OK] name=" & cl.Name &
                    " sheetStart=(" & Fmt(cl.SheetStartX) & ";" & Fmt(cl.SheetStartY) & ")" &
                    " sheetEnd=(" & Fmt(cl.SheetEndX) & ";" & Fmt(cl.SheetEndY) & ")" &
                    " persistent=True")
                Return True
            Catch ex As Exception
                DeleteObjectBestEffort(lineObj)
                Log("[DIMPATTERN][AXISLINE][FAIL] name=" & If(cl Is Nothing, "", cl.Name) &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreatePlannedNote(sheet As Sheet, ann As PlannedAnnotation) As Boolean
            Log("[DIMPATTERN][NOTE][TRY] text=""" & ann.Text & """")
            Dim targetIndex = If(ann.TargetHole Is Nothing, 0, ann.TargetHole.CircleIndex)
            Log("[DIMPATTERN][NOTE][TARGET] circleIdx=" & targetIndex.ToString(CultureInfo.InvariantCulture))
            Try
                If ann.TargetHole IsNot Nothing AndAlso ann.TargetHole.SourceCircle IsNot Nothing AndAlso ann.TargetHole.SourceCircle.SourceCircleObject IsNot Nothing Then
                    Dim balloons As Object = sheet.Balloons
                    Dim balloon = CallByName(balloons, "AddByTerminator", CallType.Method, ann.TargetHole.SourceCircle.SourceCircleObject, ann.PlacementSheetX, ann.PlacementSheetY, 0.0R, True)
                    If balloon IsNot Nothing Then
                        Try : CallByName(balloon, "BalloonText", CallType.Let, ann.Text) : Catch : End Try
                        Try : CallByName(balloon, "BalloonDisplayedText", CallType.Let, ann.Text) : Catch : End Try
                        Log("[DIMPATTERN][NOTE][OK] method=Sheet.Balloons.AddByTerminator")
                        Return True
                    End If
                    Log("[DIMPATTERN][NOTE][FAIL] message=Balloons.AddByTerminator returned Nothing")
                Else
                    Log("[DIMPATTERN][NOTE][FAIL] message=target circle missing")
                End If
            Catch ex As Exception
                Log("[DIMPATTERN][NOTE][FAIL] message=" & OneLine(ex.Message))
            End Try
            Try
                Dim tb As Object = Nothing
                Try : tb = sheet.TextBoxes.Add(ann.PlacementSheetX, ann.PlacementSheetY, ann.Text) : Catch : End Try
                If tb Is Nothing Then tb = CallByName(sheet.TextBoxes, "Add", CallType.Method, ann.PlacementSheetX, ann.PlacementSheetY, 0.0R, ann.Text)
                If tb IsNot Nothing Then
                    Log("[DIMPATTERN][NOTE][PARTIAL] reason=text_without_leader")
                Else
                    Log("[DIMPATTERN][NOTE][FAIL] message=TextBoxes.Add returned Nothing")
                End If
            Catch textEx As Exception
                Log("[DIMPATTERN][NOTE][FAIL] message=" & OneLine(textEx.Message))
            End Try
            Return False
        End Function

        Private Function TryCreatePlannedDistanceDimension(dims As Dimensions, plan As HolePatternDimensionPlan, viewInfo As DVGeom2ViewInfo, pd As PlannedDimension) As Boolean
            Dim family = If(String.Equals(pd.DimType, "ChainX", StringComparison.OrdinalIgnoreCase), "CHAINX", If(String.Equals(pd.DimType, "YPosition", StringComparison.OrdinalIgnoreCase), "YDIM", pd.DimType.ToUpperInvariant()))
            Dim shortName = If(family = "CHAINX", "DIM" & NumericSuffix(pd.Name), pd.Name)
            If family = "YDIM" Then Log("[DIMPATTERN][YDIM][TRY] expected=" & Fmt(pd.ExpectedValueRaw))
            Log("[DIMPATTERN][" & family & "][" & shortName & "][TRY] expected=" & Fmt(pd.ExpectedValueRaw))
            If family = "CHAINX" Then Log("[DIMPATTERN][CHAINX][LEVEL] ySheet=" & Fmt(pd.PlacementSheetY))
            Try
                Dim obj1 As Object = Nothing
                Dim obj2 As Object = Nothing
                Dim kp1 As Boolean = False
                Dim kp2 As Boolean = False
                Dim sheetX1 As Double = 0.0R
                Dim sheetY1 As Double = 0.0R
                Dim sheetX2 As Double = 0.0R
                Dim sheetY2 As Double = 0.0R
                If Not ResolvePlanEndpoint(plan, pd, True, obj1, kp1, sheetX1, sheetY1) Then
                    Log("[DIMPATTERN][" & family & "][" & shortName & "][FAIL] message=from endpoint missing: " & pd.FromRole)
                    Log("[DIMPATTERN][VERIFY] name=" & pd.Name & " value=NaN expected=" & Fmt(pd.ExpectedValueRaw) & " diff=NaN ok=False")
                    Return False
                End If
                If Not ResolvePlanEndpoint(plan, pd, False, obj2, kp2, sheetX2, sheetY2) Then
                    Log("[DIMPATTERN][" & family & "][" & shortName & "][FAIL] message=to endpoint missing: " & pd.ToRole)
                    Log("[DIMPATTERN][VERIFY] name=" & pd.Name & " value=NaN expected=" & Fmt(pd.ExpectedValueRaw) & " diff=NaN ok=False")
                    Return False
                End If
                Dim preferredTrack As Double = If(String.Equals(pd.Orientation, "V", StringComparison.OrdinalIgnoreCase), pd.PlacementSheetX - sheetX2, pd.PlacementSheetY - sheetY2)
                Dim lastValue As Double = Double.NaN
                Dim lastDiff As Double = Double.NaN
                Dim attempt As New DistanceCoordinateAttempt With {.Name = "raw", .X1 = pd.FromRawX, .Y1 = pd.FromRawY, .X2 = pd.ToRawX, .Y2 = pd.ToRawY}
                Log("[DIMPATTERN][CREATE][SELECT] name=" & pd.Name &
                    " method=AddDistanceBetweenObjects space=raw kp1=False kp2=False reason=probe_validated")
                Log("[DIMPATTERN][CREATE][COORD] name=" & pd.Name &
                    " space=" & attempt.Name &
                    " from=(" & Fmt(attempt.X1) & ";" & Fmt(attempt.Y1) & ")" &
                    " to=(" & Fmt(attempt.X2) & ";" & Fmt(attempt.Y2) & ")")
                If TryCreateVerifyDistanceCandidate(dims, viewInfo, obj1, obj2, attempt, False, False, preferredTrack, pd.ExpectedValueRaw, family, shortName, pd.Name, pd.Orientation, pd.PlacementSheetX, pd.PlacementSheetY, False, lastValue, lastDiff) Then Return True
                If TryCreateVerifyDistanceCandidate(dims, viewInfo, obj1, obj2, attempt, False, False, preferredTrack, pd.ExpectedValueRaw, family, shortName, pd.Name, pd.Orientation, pd.PlacementSheetX, pd.PlacementSheetY, True, lastValue, lastDiff) Then Return True
                Log("[DIMPATTERN][" & family & "][" & shortName & "][FAIL] message=validated_raw_false_false_failed value=" & Fmt(lastValue) & " expected=" & Fmt(pd.ExpectedValueRaw) & " diff=" & Fmt(lastDiff))
                Log("[DIMPATTERN][VERIFY] name=" & pd.Name & " value=" & Fmt(lastValue) & " expected=" & Fmt(pd.ExpectedValueRaw) & " diff=" & Fmt(lastDiff) & " ok=False")
                Return False
            Catch ex As Exception
                Log("[DIMPATTERN][" & family & "][" & shortName & "][FAIL] message=" & OneLine(ex.Message))
                Log("[DIMPATTERN][VERIFY] name=" & pd.Name & " value=NaN expected=" & Fmt(pd.ExpectedValueRaw) & " diff=NaN ok=False")
                Return False
            End Try
        End Function

        Private Class DistanceCoordinateAttempt
            Public Property Name As String = ""
            Public Property X1 As Double
            Public Property Y1 As Double
            Public Property X2 As Double
            Public Property Y2 As Double
        End Class

        Private Sub ProbePatternDistanceCreation(draftDoc As DraftDocument,
                                                 viewInfo As DVGeom2ViewInfo,
                                                 plan As HolePatternDimensionPlan,
                                                 result As DimPatternResult)
            _probeLog = New StringBuilder()
            Log("[DIMPATTERN][PROBE][ENTER]")
            If plan Is Nothing OrElse viewInfo Is Nothing Then
                Log("[DIMPATTERN][PROBE][FAIL] reason=missing_plan_or_view")
                WriteProbeArtifact(plan)
                Return
            End If
            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            If sheet Is Nothing Then
                Log("[DIMPATTERN][PROBE][FAIL] reason=missing_sheet")
                WriteProbeArtifact(plan)
                Return
            End If
            Dim dims As Dimensions = Nothing
            Try
                Try : sheet.Activate() : Catch : End Try
                dims = CType(sheet.Dimensions, Dimensions)
            Catch ex As Exception
                Log("[DIMPATTERN][PROBE][FAIL] reason=sheet_dimensions message=" & OneLine(ex.Message))
                WriteProbeArtifact(plan)
                Return
            End Try

            Dim names = New String() {"ChainX_1", "ChainX_2", "ChainX_4", "TopRowY"}
            For Each name In names
                Dim pd = plan.PlannedDimensions.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                If pd Is Nothing Then Continue For
                ProbeOnePlannedDistance(dims, viewInfo, plan, pd)
            Next
            Try : draftDoc.UpdateAll(True) : Catch : End Try
            Log("[DIMPATTERN][PROBE][END] persistent=False")
            WriteProbeArtifact(plan)
        End Sub

        Private Sub ProbeCenterAnchorCreation(draftDoc As DraftDocument,
                                              viewInfo As DVGeom2ViewInfo,
                                              plan As HolePatternDimensionPlan,
                                              result As DimPatternResult)
            _probeLog = New StringBuilder()
            Log("[DIMPATTERN][ANCHOR][ENTER]")
            If plan Is Nothing OrElse viewInfo Is Nothing Then
                Log("[DIMPATTERN][ANCHOR][FAIL] reason=missing_plan_or_view")
                WriteProbeArtifact(plan)
                Return
            End If
            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
            If sheet Is Nothing OrElse dv Is Nothing Then
                Log("[DIMPATTERN][ANCHOR][FAIL] reason=missing_sheet_or_drawingview")
                WriteProbeArtifact(plan)
                Return
            End If

            Dim dims As Dimensions = Nothing
            Try
                Try : sheet.Activate() : Catch : End Try
                dims = CType(sheet.Dimensions, Dimensions)
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][FAIL] reason=sheet_dimensions message=" & OneLine(ex.Message))
                WriteProbeArtifact(plan)
                Return
            End Try

            Dim beforeCount = SafeGraphicMembersCount(dv)
            Log("[DIMPATTERN][ANCHOR][GRAPHICMEMBERS][BEFORE] count=" & beforeCount.ToString(CultureInfo.InvariantCulture))
            Try
                CallByName(dv, "RetrieveCenterLinesCenterMarks", CallType.Method,
                           True, "", False, True, True, True, False, False, True, False, True, True, True, True)
                Log("[DIMPATTERN][ANCHOR][RETRIEVE_CENTERMARKS][OK]")
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][RETRIEVE_CENTERMARKS][FAIL] message=" & OneLine(ex.Message))
            End Try

            Dim afterCount = SafeGraphicMembersCount(dv)
            Log("[DIMPATTERN][ANCHOR][GRAPHICMEMBERS][AFTER] count=" & afterCount.ToString(CultureInfo.InvariantCulture))
            If afterCount > beforeCount Then
                For i As Integer = beforeCount + 1 To afterCount
                    ProbeGraphicMemberAnchorCandidate(dims, dv, plan, i)
                Next
            Else
                Log("[DIMPATTERN][ANCHOR][GRAPHICMEMBERS][NO_NEW_MEMBERS]")
            End If

            Dim oldScaleDims As Boolean = False
            Dim scaleDimsReadable As Boolean = False
            Try
                oldScaleDims = Convert.ToBoolean(CallByName(dv, "ScaleDimensionsAndAnnotations", CallType.Get), CultureInfo.InvariantCulture)
                scaleDimsReadable = True
                Log("[DIMPATTERN][ANCHOR][SCALE_DIMS_ANN][OLD] value=" & oldScaleDims.ToString())
                CallByName(dv, "ScaleDimensionsAndAnnotations", CallType.Let, True)
                Log("[DIMPATTERN][ANCHOR][SCALE_DIMS_ANN][SET] value=True")
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][SCALE_DIMS_ANN][FAIL] message=" & OneLine(ex.Message))
            End Try

            For Each pd In plan.PlannedDimensions.Where(Function(d) d IsNot Nothing AndAlso
                                                            (String.Equals(d.Name, "ChainX_1", StringComparison.OrdinalIgnoreCase) OrElse
                                                             String.Equals(d.Name, "ChainX_2", StringComparison.OrdinalIgnoreCase) OrElse
                                                             String.Equals(d.Name, "ChainX_3", StringComparison.OrdinalIgnoreCase) OrElse
                                                             String.Equals(d.Name, "ChainX_4", StringComparison.OrdinalIgnoreCase) OrElse
                                                             String.Equals(d.Name, "TopRowY", StringComparison.OrdinalIgnoreCase)))
                ProbeAuxSheetLineAddLength(dims, sheet, viewInfo, pd)
                ProbeAuxScaledSheetLineAddLength(dims, sheet, viewInfo, pd)
                ProbeAuxReanchorAddLength(dims, sheet, draftDoc, viewInfo, pd)
                ProbeAuxReattachAddLength(dims, sheet, draftDoc, viewInfo, pd)
            Next

            If scaleDimsReadable Then
                Try
                    CallByName(dv, "ScaleDimensionsAndAnnotations", CallType.Let, oldScaleDims)
                    Log("[DIMPATTERN][ANCHOR][SCALE_DIMS_ANN][RESTORE] value=" & oldScaleDims.ToString())
                Catch ex As Exception
                    Log("[DIMPATTERN][ANCHOR][SCALE_DIMS_ANN][RESTORE_FAIL] message=" & OneLine(ex.Message))
                End Try
            End If

            Try
                CallByName(dv, "RetrieveCenterLinesCenterMarks", CallType.Method,
                           False, "", False, True, True, True, False, False, True, False, True, True, True, True)
                Log("[DIMPATTERN][ANCHOR][REMOVE_CENTERMARKS][OK]")
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][REMOVE_CENTERMARKS][FAIL] message=" & OneLine(ex.Message))
            End Try
            Try : draftDoc.UpdateAll(True) : Catch : End Try
            Log("[DIMPATTERN][ANCHOR][END] persistent=False")
            WriteProbeArtifact(plan)
        End Sub

        Private Function SafeGraphicMembersCount(dv As DrawingView) As Integer
            If dv Is Nothing Then Return -1
            Try
                Dim members As Object = CallByName(dv, "GraphicMembers", CallType.Get)
                If members Is Nothing Then Return -1
                Return CInt(CallByName(members, "Count", CallType.Get))
            Catch
                Return -1
            End Try
        End Function

        Private Sub ProbeGraphicMemberAnchorCandidate(dims As Dimensions,
                                                      dv As DrawingView,
                                                      plan As HolePatternDimensionPlan,
                                                      memberIndex As Integer)
            Dim d As Dimension = Nothing
            Try
                Dim members As Object = CallByName(dv, "GraphicMembers", CallType.Get)
                Dim gm As Object = CallByName(members, "Item", CallType.Get, memberIndex)
                Dim typeNameText = If(gm Is Nothing, "Nothing", TypeName(gm))
                Log("[DIMPATTERN][ANCHOR][GM][TRY] index=" & memberIndex.ToString(CultureInfo.InvariantCulture) & " type=" & typeNameText)
                If gm Is Nothing Then Return
                Dim refObj As Object = CallByName(dv, "GetReferenceToGraphicMember2", CallType.Get, gm)
                If refObj Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][GM][FAIL] index=" & memberIndex.ToString(CultureInfo.InvariantCulture) & " reason=reference_nothing")
                    Return
                End If
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][GM][FAIL] index=" & memberIndex.ToString(CultureInfo.InvariantCulture) & " reason=addlength_returned_nothing")
                    Return
                End If
                LogAnchorDimensionResult(d, plan, "graphicMemberIndex=" & memberIndex.ToString(CultureInfo.InvariantCulture))
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][GM][FAIL] index=" & memberIndex.ToString(CultureInfo.InvariantCulture) & " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
            End Try
        End Sub

        Private Sub ProbeAuxSheetLineAddLength(dims As Dimensions,
                                               sheet As Sheet,
                                               viewInfo As DVGeom2ViewInfo,
                                               pd As PlannedDimension)
            Dim lineObj As Object = Nothing
            Dim d As Dimension = Nothing
            Try
                Log("[DIMPATTERN][ANCHOR][AUX_SHEET_LINE][TRY] name=" & pd.Name &
                    " sheetFrom=(" & Fmt(pd.FromSheetX) & ";" & Fmt(pd.FromSheetY) & ")" &
                    " sheetTo=(" & Fmt(pd.ToSheetX) & ";" & Fmt(pd.ToSheetY) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method, pd.FromSheetX, pd.FromSheetY, pd.ToSheetX, pd.ToSheetY)
                If lineObj Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_SHEET_LINE][FAIL] name=" & pd.Name & " reason=line_returned_nothing")
                    Return
                End If
                Dim refObj As Object = lineObj
                Try : refObj = CallByName(lineObj, "Reference", CallType.Get) : Catch : End Try
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_SHEET_LINE][FAIL] name=" & pd.Name & " reason=addlength_returned_nothing")
                    Return
                End If
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                Log("[DIMPATTERN][ANCHOR][AUX_SHEET_LINE][RESULT] name=" & pd.Name &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & (Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance).ToString() &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " range=" & ReadDimensionRangeText(d))
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][AUX_SHEET_LINE][FAIL] name=" & pd.Name & " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
                Try
                    If lineObj IsNot Nothing Then CallByName(lineObj, "Delete", CallType.Method)
                Catch
                End Try
            End Try
        End Sub

        Private Sub ProbeAuxScaledSheetLineAddLength(dims As Dimensions,
                                                     sheet As Sheet,
                                                     viewInfo As DVGeom2ViewInfo,
                                                     pd As PlannedDimension)
            Dim lineObj As Object = Nothing
            Dim d As Dimension = Nothing
            Try
                Dim scaleFactor As Double = ReadViewScaleFactor(viewInfo)
                If scaleFactor <= 0.0R Then scaleFactor = 1.0R
                Dim factor As Double = 1.0R / scaleFactor
                Dim sx1 = pd.FromSheetX
                Dim sy1 = pd.FromSheetY
                Dim sx2 = sx1 + (pd.ToSheetX - pd.FromSheetX) * factor
                Dim sy2 = sy1 + (pd.ToSheetY - pd.FromSheetY) * factor
                Log("[DIMPATTERN][ANCHOR][AUX_SCALED_SHEET_LINE][TRY] name=" & pd.Name &
                    " scaleFactor=" & Fmt(scaleFactor) &
                    " factor=" & Fmt(factor) &
                    " sheetFrom=(" & Fmt(sx1) & ";" & Fmt(sy1) & ")" &
                    " sheetTo=(" & Fmt(sx2) & ";" & Fmt(sy2) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method, sx1, sy1, sx2, sy2)
                If lineObj Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_SCALED_SHEET_LINE][FAIL] name=" & pd.Name & " reason=line_returned_nothing")
                    Return
                End If
                Dim refObj As Object = lineObj
                Try : refObj = CallByName(lineObj, "Reference", CallType.Get) : Catch : End Try
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_SCALED_SHEET_LINE][FAIL] name=" & pd.Name & " reason=addlength_returned_nothing")
                    Return
                End If
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                Log("[DIMPATTERN][ANCHOR][AUX_SCALED_SHEET_LINE][RESULT] name=" & pd.Name &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & (Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance).ToString() &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " range=" & ReadDimensionRangeText(d))
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][AUX_SCALED_SHEET_LINE][FAIL] name=" & pd.Name & " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
                Try
                    If lineObj IsNot Nothing Then CallByName(lineObj, "Delete", CallType.Method)
                Catch
                End Try
            End Try
        End Sub

        Private Sub ProbeAuxReanchorAddLength(dims As Dimensions,
                                              sheet As Sheet,
                                              draftDoc As DraftDocument,
                                              viewInfo As DVGeom2ViewInfo,
                                              pd As PlannedDimension)
            If dims Is Nothing OrElse sheet Is Nothing OrElse pd Is Nothing Then Return
            Dim pairs As Tuple(Of Integer, Integer, String)() = {
                Tuple.Create(1, 2, "idx1_idx2"),
                Tuple.Create(2, 1, "idx2_idx1"),
                Tuple.Create(0, 1, "idx0_idx1"),
                Tuple.Create(1, 0, "idx1_idx0"),
                Tuple.Create(0, 2, "idx0_idx2"),
                Tuple.Create(2, 0, "idx2_idx0")
            }
            For Each pair In pairs
                ProbeAuxReanchorAttempt(dims, sheet, draftDoc, viewInfo, pd, pair.Item1, pair.Item2, pair.Item3)
            Next
        End Sub

        Private Sub ProbeAuxReanchorAttempt(dims As Dimensions,
                                            sheet As Sheet,
                                            draftDoc As DraftDocument,
                                            viewInfo As DVGeom2ViewInfo,
                                            pd As PlannedDimension,
                                            fromKeyPointIndex As Integer,
                                            toKeyPointIndex As Integer,
                                            attemptName As String)
            Dim lineObj As Object = Nothing
            Dim d As Dimension = Nothing
            Try
                Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][TRY] name=" & pd.Name &
                    " attempt=" & attemptName &
                    " fromKp=" & fromKeyPointIndex.ToString(CultureInfo.InvariantCulture) &
                    " toKp=" & toKeyPointIndex.ToString(CultureInfo.InvariantCulture) &
                    " sheetFrom=(" & Fmt(pd.FromSheetX) & ";" & Fmt(pd.FromSheetY) & ")" &
                    " sheetTo=(" & Fmt(pd.ToSheetX) & ";" & Fmt(pd.ToSheetY) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method, pd.FromSheetX, pd.FromSheetY, pd.ToSheetX, pd.ToSheetY)
                If lineObj Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][FAIL] name=" & pd.Name & " attempt=" & attemptName & " reason=line_returned_nothing")
                    Return
                End If
                Dim refObj As Object = lineObj
                Try : refObj = CallByName(lineObj, "Reference", CallType.Get) : Catch : End Try
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][FAIL] name=" & pd.Name & " attempt=" & attemptName & " reason=addlength_returned_nothing")
                    Return
                End If

                Dim initialValue = ReadDimensionValue(d)
                Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][INITIAL] name=" & pd.Name &
                    " attempt=" & attemptName &
                    " value=" & Fmt(initialValue) &
                    " status=" & ReadDimensionStatusText(d) &
                    " related=" & ReadDimensionRelatedCountText(d) &
                    " range=" & ReadDimensionRangeText(d))

                CallByName(d, "SetKeyPoint", CallType.Method, fromKeyPointIndex, pd.FromSheetX, pd.FromSheetY, 0.0R)
                Try : CallByName(draftDoc, "UpdateAll", CallType.Method, True) : Catch : End Try
                CallByName(d, "SetKeyPoint", CallType.Method, toKeyPointIndex, pd.ToSheetX, pd.ToSheetY, 0.0R)
                Try : CallByName(draftDoc, "UpdateAll", CallType.Method, True) : Catch : End Try

                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][RESULT] name=" & pd.Name &
                    " attempt=" & attemptName &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & valueOk.ToString() &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " status=" & ReadDimensionStatusText(d) &
                    " related=" & ReadDimensionRelatedCountText(d) &
                    " range=" & ReadDimensionRangeText(d))
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][AUX_REANCHOR][FAIL] name=" & pd.Name &
                    " attempt=" & attemptName &
                    " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
                Try
                    If lineObj IsNot Nothing Then CallByName(lineObj, "Delete", CallType.Method)
                Catch
                End Try
            End Try
        End Sub

        Private Sub ProbeAuxReattachAddLength(dims As Dimensions,
                                              sheet As Sheet,
                                              draftDoc As DraftDocument,
                                              viewInfo As DVGeom2ViewInfo,
                                              pd As PlannedDimension)
            Dim lineObj As Object = Nothing
            Dim d As Dimension = Nothing
            Try
                Dim dv As DrawingView = If(viewInfo Is Nothing, Nothing, TryCast(viewInfo.ViewObject, DrawingView))
                If dims Is Nothing OrElse sheet Is Nothing OrElse dv Is Nothing OrElse pd Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][FAIL] name=" & If(pd Is Nothing, "", pd.Name) & " reason=missing_dims_sheet_view_or_dimension")
                    Return
                End If
                Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][TRY] name=" & pd.Name &
                    " method=AddLength(aux_sheet_line)+ReattachToDrawingView" &
                    " sheetFrom=(" & Fmt(pd.FromSheetX) & ";" & Fmt(pd.FromSheetY) & ")" &
                    " sheetTo=(" & Fmt(pd.ToSheetX) & ";" & Fmt(pd.ToSheetY) & ")" &
                    " expected=" & Fmt(pd.ExpectedValueRaw))
                lineObj = CallByName(sheet.Lines2d, "AddBy2Points", CallType.Method, pd.FromSheetX, pd.FromSheetY, pd.ToSheetX, pd.ToSheetY)
                If lineObj Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][FAIL] name=" & pd.Name & " reason=line_returned_nothing")
                    Return
                End If
                Dim refObj As Object = lineObj
                Try : refObj = CallByName(lineObj, "Reference", CallType.Get) : Catch : End Try
                d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][FAIL] name=" & pd.Name & " reason=addlength_returned_nothing")
                    Return
                End If
                Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][INITIAL] name=" & pd.Name &
                    " value=" & Fmt(ReadDimensionValue(d)) &
                    " status=" & ReadDimensionStatusText(d) &
                    " related=" & ReadDimensionRelatedCountText(d) &
                    " range=" & ReadDimensionRangeText(d))

                Dim reattachStatus As String = ""
                Try
                    reattachStatus = Convert.ToString(CallByName(d, "ReattachToDrawingView", CallType.Method, dv), CultureInfo.InvariantCulture)
                Catch ex As Exception
                    Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][REATTACH_FAIL] name=" & pd.Name & " message=" & OneLine(ex.Message))
                    Return
                End Try
                Try : CallByName(draftDoc, "UpdateAll", CallType.Method, True) : Catch : End Try

                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                Dim sheetSafe = CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True)
                Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][RESULT] name=" & pd.Name &
                    " reattachStatus=" & reattachStatus &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & valueOk.ToString() &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " status=" & ReadDimensionStatusText(d) &
                    " related=" & ReadDimensionRelatedCountText(d) &
                    " range=" & ReadDimensionRangeText(d))
            Catch ex As Exception
                Log("[DIMPATTERN][ANCHOR][AUX_REATTACH][FAIL] name=" & If(pd Is Nothing, "", pd.Name) & " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
                Try
                    If lineObj IsNot Nothing Then CallByName(lineObj, "Delete", CallType.Method)
                Catch
                End Try
            End Try
        End Sub

        Private Function ReadViewScaleFactor(viewInfo As DVGeom2ViewInfo) As Double
            If viewInfo Is Nothing Then Return 1.0R
            Dim parsed As Double = 1.0R
            If Not String.IsNullOrWhiteSpace(viewInfo.ScaleFactor) AndAlso Double.TryParse(viewInfo.ScaleFactor, NumberStyles.Float, CultureInfo.InvariantCulture, parsed) Then
                Return parsed
            End If
            Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
            If dv IsNot Nothing Then
                Try : Return CDbl(dv.ScaleFactor) : Catch : End Try
            End If
            Return 1.0R
        End Function

        Private Sub LogAnchorDimensionResult(d As Dimension, plan As HolePatternDimensionPlan, label As String)
            Dim value = ReadDimensionValue(d)
            Dim nearestName As String = ""
            Dim nearestDiff As Double = Double.NaN
            If plan IsNot Nothing AndAlso plan.PlannedDimensions IsNot Nothing Then
                For Each pd In plan.PlannedDimensions.Where(Function(x) x IsNot Nothing AndAlso Not String.Equals(x.DimType, "ExistingTotal", StringComparison.OrdinalIgnoreCase))
                    Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                    If Double.IsNaN(nearestDiff) OrElse (Not Double.IsNaN(diff) AndAlso diff < nearestDiff) Then
                        nearestDiff = diff
                        nearestName = pd.Name
                    End If
                Next
            End If
            Log("[DIMPATTERN][ANCHOR][DIM][RESULT] " & label &
                " value=" & Fmt(value) &
                " nearestPlan=" & nearestName &
                " nearestDiff=" & Fmt(nearestDiff) &
                " range=" & ReadDimensionRangeText(d) &
                " status=" & ReadDimensionStatusText(d) &
                " related=" & ReadDimensionRelatedCountText(d))
        End Sub

        Private Sub WriteProbeArtifact(plan As HolePatternDimensionPlan)
            Try
                If _probeLog Is Nothing Then Return
                Dim folder As String = ""
                If plan IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(plan.PlanArtifactPath) Then
                    folder = System.IO.Path.GetDirectoryName(plan.PlanArtifactPath)
                End If
                If String.IsNullOrWhiteSpace(folder) Then folder = DVGeometryAuditController.GetLogsFolder()
                If Not Directory.Exists(folder) Then Directory.CreateDirectory(folder)
                Dim path = System.IO.Path.Combine(folder, "dimpattern_probe_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".txt")
                File.WriteAllText(path, _probeLog.ToString(), Encoding.UTF8)
                Dim old = _probeLog
                _probeLog = Nothing
                Log("[DIMPATTERN][PROBE][ARTIFACT] path=" & path)
                _probeLog = old
            Catch ex As Exception
                Log("[DIMPATTERN][PROBE][ARTIFACT][FAIL] message=" & OneLine(ex.Message))
            Finally
                _probeLog = Nothing
            End Try
        End Sub

        Private Function WriteCreateArtifact(plan As HolePatternDimensionPlan) As String
            Try
                If _createLog Is Nothing Then Return ""
                Dim folder As String = ""
                If plan IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(plan.PlanArtifactPath) Then
                    folder = System.IO.Path.GetDirectoryName(plan.PlanArtifactPath)
                End If
                If String.IsNullOrWhiteSpace(folder) Then folder = DVGeometryAuditController.GetLogsFolder()
                If Not Directory.Exists(folder) Then Directory.CreateDirectory(folder)
                Dim path As String = System.IO.Path.Combine(folder, "dimpattern_create_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".txt")
                File.WriteAllText(path, _createLog.ToString(), Encoding.UTF8)
                Return path
            Catch
                Return ""
            End Try
        End Function

        Private Sub ProbeOnePlannedDistance(dims As Dimensions,
                                            viewInfo As DVGeom2ViewInfo,
                                            plan As HolePatternDimensionPlan,
                                            pd As PlannedDimension)
            Log("[DIMPATTERN][PROBE][DIM] name=" & pd.Name &
                " expected=" & Fmt(pd.ExpectedValueRaw) &
                " from=" & pd.FromRole &
                " to=" & pd.ToRole)
            Dim obj1 As Object = Nothing
            Dim obj2 As Object = Nothing
            Dim kp1Default As Boolean = False
            Dim kp2Default As Boolean = False
            Dim sx1 As Double = 0.0R
            Dim sy1 As Double = 0.0R
            Dim sx2 As Double = 0.0R
            Dim sy2 As Double = 0.0R
            If Not ResolvePlanEndpoint(plan, pd, True, obj1, kp1Default, sx1, sy1) Then
                Log("[DIMPATTERN][PROBE][DIM][SKIP] reason=from_endpoint_missing")
                Return
            End If
            If Not ResolvePlanEndpoint(plan, pd, False, obj2, kp2Default, sx2, sy2) Then
                Log("[DIMPATTERN][PROBE][DIM][SKIP] reason=to_endpoint_missing")
                Return
            End If

            Dim attempts As New List(Of DistanceCoordinateAttempt) From {
                New DistanceCoordinateAttempt With {.Name = "plan_sheet", .X1 = pd.FromSheetX, .Y1 = pd.FromSheetY, .X2 = pd.ToSheetX, .Y2 = pd.ToSheetY},
                New DistanceCoordinateAttempt With {.Name = "resolved_sheet", .X1 = sx1, .Y1 = sy1, .X2 = sx2, .Y2 = sy2},
                New DistanceCoordinateAttempt With {.Name = "raw", .X1 = pd.FromRawX, .Y1 = pd.FromRawY, .X2 = pd.ToRawX, .Y2 = pd.ToRawY}
            }

            Dim kpPairs As New List(Of KeyValuePair(Of Boolean, Boolean)) From {
                New KeyValuePair(Of Boolean, Boolean)(kp1Default, kp2Default),
                New KeyValuePair(Of Boolean, Boolean)(False, True),
                New KeyValuePair(Of Boolean, Boolean)(True, False),
                New KeyValuePair(Of Boolean, Boolean)(False, False),
                New KeyValuePair(Of Boolean, Boolean)(True, True)
            }

            For Each attempt In attempts
                For Each pair In kpPairs
                    ProbeCandidate(dims, viewInfo, pd, obj1, obj2, attempt, pair.Key, pair.Value, useEx:=False)
                    ProbeCandidate(dims, viewInfo, pd, obj1, obj2, attempt, pair.Key, pair.Value, useEx:=True)
                    If EnableDimInitDataProbe Then
                        ProbeDimInitCandidate(dims, viewInfo, pd, obj1, obj2, attempt, pair.Key, pair.Value, "objects")
                        Dim ref1 = SafeReferenceObject(obj1)
                        Dim ref2 = SafeReferenceObject(obj2)
                        If ref1 IsNot Nothing AndAlso ref2 IsNot Nothing Then ProbeDimInitCandidate(dims, viewInfo, pd, ref1, ref2, attempt, pair.Key, pair.Value, "references")
                    End If
                Next
            Next
            If Not EnableDimInitDataProbe Then Log("[DIMPATTERN][PROBE][SKIP] method=AddDimension_DimInitData reason=throws_E_POINTER_under_debugger")
        End Sub

        Private Sub ProbeDimInitCandidate(dims As Dimensions,
                                          viewInfo As DVGeom2ViewInfo,
                                          pd As PlannedDimension,
                                          obj1 As Object,
                                          obj2 As Object,
                                          attempt As DistanceCoordinateAttempt,
                                          kp1 As Boolean,
                                          kp2 As Boolean,
                                          sourceKind As String)
            Dim d As Dimension = Nothing
            Try
                Log("[DIMPATTERN][PROBE][TRY] name=" & pd.Name &
                    " method=AddDimension_DimInitData" &
                    " source=" & sourceKind &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString() &
                    " p1=(" & Fmt(attempt.X1) & ";" & Fmt(attempt.Y1) & ")" &
                    " p2=(" & Fmt(attempt.X2) & ";" & Fmt(attempt.Y2) & ")")
                Dim initObj As Object = dims.DimInitData
                If initObj Is Nothing Then
                    Log("[DIMPATTERN][PROBE][RESULT] name=" & pd.Name & " method=AddDimension_DimInitData created=False reason=DimInitData_missing")
                    Return
                End If
                Try : CallByName(initObj, "ClearCreationData", CallType.Method) : Catch : End Try
                Try : CallByName(initObj, "ClearParents", CallType.Method) : Catch : End Try
                Try : CallByName(initObj, "ClearAxis", CallType.Method) : Catch : End Try
                Try : CallByName(initObj, "SetType", CallType.Method, 1) : Catch : End Try ' igDimTypeLinear
                Try : CallByName(initObj, "SetAxisMode", CallType.Method, 0) : Catch : End Try ' igDimAxisModeDefault
                CallByName(initObj, "SetNumberOfParents", CallType.Method, 2)
                CallByName(initObj, "SetParentByIndex", CallType.Method, 1, obj1, kp1, False, False, False, attempt.X1, attempt.Y1, 0.0R)
                CallByName(initObj, "SetParentByIndex", CallType.Method, 2, obj2, kp2, False, False, False, attempt.X2, attempt.Y2, 0.0R)
                Try : CallByName(initObj, "SetDimPosition", CallType.Method, pd.PlacementSheetX, pd.PlacementSheetY, 0.0R) : Catch : End Try
                Try : CallByName(initObj, "SetDimPositionMode", CallType.Method, True) : Catch : End Try
                Dim created As Object = Nothing
                Try
                    created = dims.AddDimension(initObj)
                Catch ex As System.Runtime.InteropServices.COMException
                    Log("[DIMPATTERN][PROBE][FAIL] name=" & pd.Name &
                        " method=AddDimension_DimInitData" &
                        " source=" & sourceKind &
                        " hresult=0x" & ex.ErrorCode.ToString("X8", CultureInfo.InvariantCulture) &
                        " message=" & OneLine(ex.Message))
                    Return
                End Try
                d = TryCast(created, Dimension)
                If d Is Nothing Then
                    Log("[DIMPATTERN][PROBE][RESULT] name=" & pd.Name & " method=AddDimension_DimInitData created=False")
                    Return
                End If
                Try : d.Constraint = False : Catch : End Try
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim rangeText = ReadDimensionRangeText(d)
                Dim statusText = ReadDimensionStatusText(d)
                Dim relatedText = ReadDimensionRelatedCountText(d)
                Dim safeRange = CreatedDimensionRangeSafe(d, viewInfo, pd.Name)
                Log("[DIMPATTERN][PROBE][RESULT] name=" & pd.Name &
                    " method=AddDimension_DimInitData" &
                    " source=" & sourceKind &
                    " created=True" &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & (Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance).ToString() &
                    " rangeSafe=" & safeRange.ToString() &
                    " status=" & statusText &
                    " related=" & relatedText &
                    " range=" & rangeText)
            Catch ex As Exception
                Log("[DIMPATTERN][PROBE][FAIL] name=" & pd.Name &
                    " method=AddDimension_DimInitData" &
                    " source=" & sourceKind &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString() &
                    " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
            End Try
        End Sub

        Private Function SafeReferenceObject(obj As Object) As Object
            If obj Is Nothing Then Return Nothing
            Try
                Return CallByName(obj, "Reference", CallType.Get)
            Catch
                Return Nothing
            End Try
        End Function

        Private Sub ProbeCandidate(dims As Dimensions,
                                   viewInfo As DVGeom2ViewInfo,
                                   pd As PlannedDimension,
                                   obj1 As Object,
                                   obj2 As Object,
                                   attempt As DistanceCoordinateAttempt,
                                   kp1 As Boolean,
                                   kp2 As Boolean,
                                   useEx As Boolean)
            Dim methodName = If(useEx, "AddDistanceBetweenObjectsEX", "AddDistanceBetweenObjects")
            Dim d As Dimension = Nothing
            Try
                Log("[DIMPATTERN][PROBE][TRY] name=" & pd.Name &
                    " method=" & methodName &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString() &
                    " p1=(" & Fmt(attempt.X1) & ";" & Fmt(attempt.Y1) & ")" &
                    " p2=(" & Fmt(attempt.X2) & ";" & Fmt(attempt.Y2) & ")")
                If useEx Then
                    d = dims.AddDistanceBetweenObjectsEX(obj1, attempt.X1, attempt.Y1, 0.0R, kp1, False, obj2, attempt.X2, attempt.Y2, 0.0R, kp2, False)
                Else
                    d = dims.AddDistanceBetweenObjects(obj1, attempt.X1, attempt.Y1, 0.0R, kp1, obj2, attempt.X2, attempt.Y2, 0.0R, kp2)
                End If
                If d Is Nothing Then
                    Log("[DIMPATTERN][PROBE][RESULT] name=" & pd.Name & " created=False")
                    Return
                End If
                Try : d.Constraint = False : Catch : End Try
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - pd.ExpectedValueRaw))
                Dim rangeText = ReadDimensionRangeText(d)
                Dim statusText = ReadDimensionStatusText(d)
                Dim relatedText = ReadDimensionRelatedCountText(d)
                Dim safeRange = CreatedDimensionRangeSafe(d, viewInfo, pd.Name)
                Dim valueOk = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                If valueOk AndAlso Not CreatedDimensionRangeSafe(d, viewInfo, pd.Name, pd.ExpectedValueRaw, pd.Orientation, requireSheetRange:=True) Then
                    Log("[DIMPATTERN][PROBE][RELOCATE][TRY] name=" & pd.Name &
                        " targetSheet=(" & Fmt(pd.PlacementSheetX) & ";" & Fmt(pd.PlacementSheetY) & ")")
                    TryRelocateDimensionToSheetRange(d, viewInfo, pd.Name, pd.PlacementSheetX, pd.PlacementSheetY, pd.ExpectedValueRaw, pd.Orientation)
                End If
                Log("[DIMPATTERN][PROBE][RESULT] name=" & pd.Name &
                    " created=True" &
                    " value=" & Fmt(value) &
                    " expected=" & Fmt(pd.ExpectedValueRaw) &
                    " diff=" & Fmt(diff) &
                    " valueOk=" & valueOk.ToString() &
                    " rangeSafe=" & safeRange.ToString() &
                    " status=" & statusText &
                    " related=" & relatedText &
                    " range=" & rangeText)
            Catch ex As Exception
                Log("[DIMPATTERN][PROBE][FAIL] name=" & pd.Name &
                    " method=" & methodName &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString() &
                    " message=" & OneLine(ex.Message))
            Finally
                DeleteDimensionBestEffort(d)
            End Try
        End Sub

        Private Function ReadDimensionRangeText(d As Dimension) As String
            If d Is Nothing Then Return "missing"
            Try
                Dim x1 As Double = 0.0R, y1 As Double = 0.0R, x2 As Double = 0.0R, y2 As Double = 0.0R
                d.Range(x1, y1, x2, y2)
                Return "(" & Fmt(x1) & ";" & Fmt(y1) & ")-(" & Fmt(x2) & ";" & Fmt(y2) & ")"
            Catch ex As Exception
                Return "unreadable:" & OneLine(ex.Message)
            End Try
        End Function

        Private Function ReadDimensionStatusText(d As Dimension) As String
            If d Is Nothing Then Return "missing"
            Try
                Return Convert.ToString(CallByName(d, "StatusOfDimension", CallType.Get), CultureInfo.InvariantCulture)
            Catch ex As Exception
                Return "unreadable"
            End Try
        End Function

        Private Function ReadDimensionRelatedCountText(d As Dimension) As String
            If d Is Nothing Then Return "missing"
            Try
                Dim count As Integer = 0
                d.GetRelatedCount(count)
                Return count.ToString(CultureInfo.InvariantCulture)
            Catch
                Return "unreadable"
            End Try
        End Function

        Private Function ReadDimensionRelatedCountValue(d As Dimension) As Integer
            If d Is Nothing Then Return -1
            Try
                Dim count As Integer = 0
                d.GetRelatedCount(count)
                Return count
            Catch
                Return -1
            End Try
        End Function

        Private Function TryCreateVerifyDistanceCandidate(dims As Dimensions,
                                                          viewInfo As DVGeom2ViewInfo,
                                                          obj1 As Object,
                                                          obj2 As Object,
                                                          attempt As DistanceCoordinateAttempt,
                                                          kp1 As Boolean,
                                                          kp2 As Boolean,
                                                          preferredTrack As Double,
                                                          expected As Double,
                                                          family As String,
                                                          shortName As String,
                                                          verifyName As String,
                                                          orientation As String,
                                                          placementSheetX As Double,
                                                          placementSheetY As Double,
                                                          useEx As Boolean,
                                                          ByRef lastValue As Double,
                                                          ByRef lastDiff As Double) As Boolean
            Dim methodName = If(useEx, "AddDistanceBetweenObjectsEX", "AddDistanceBetweenObjects")
            Dim d As Dimension = Nothing
            Try
                If useEx Then
                    d = dims.AddDistanceBetweenObjectsEX(obj1, attempt.X1, attempt.Y1, 0.0R, kp1, False, obj2, attempt.X2, attempt.Y2, 0.0R, kp2, False)
                Else
                    d = dims.AddDistanceBetweenObjects(obj1, attempt.X1, attempt.Y1, 0.0R, kp1, obj2, attempt.X2, attempt.Y2, 0.0R, kp2)
                End If
                If d Is Nothing Then Return False
                ApplyTrackDistance(d, preferredTrack)
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - expected))
                lastValue = value
                lastDiff = diff
                Dim ok = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                If ok Then
                    If Not CreatedDimensionRangeSafe(d, viewInfo, verifyName, expected, orientation, requireSheetRange:=True) Then
                        Log("[DIMPATTERN][CREATE][RELOCATE][TRY] name=" & verifyName &
                            " targetSheet=(" & Fmt(placementSheetX) & ";" & Fmt(placementSheetY) & ")")
                        If Not TryRelocateDimensionToSheetRange(d, viewInfo, verifyName, placementSheetX, placementSheetY, expected, orientation) Then
                            DeleteDimensionBestEffort(d)
                            Return False
                        End If
                    End If
                    Log("[DIMPATTERN][" & family & "][" & shortName & "][OK] value=" & Fmt(value) &
                        " method=" & methodName &
                        " space=" & attempt.Name &
                        " kp1=" & kp1.ToString() &
                        " kp2=" & kp2.ToString())
                    Log("[DIMPATTERN][VERIFY] name=" & verifyName & " value=" & Fmt(value) & " expected=" & Fmt(expected) & " diff=" & Fmt(diff) & " ok=True")
                    Return True
                End If
                Log("[DIMPATTERN][" & family & "][" & shortName & "][REJECT] value=" & Fmt(value) &
                    " expected=" & Fmt(expected) &
                    " diff=" & Fmt(diff) &
                    " method=" & methodName &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString())
                DeleteDimensionBestEffort(d)
                Return False
            Catch ex As Exception
                DeleteDimensionBestEffort(d)
                Log("[DIMPATTERN][" & family & "][" & shortName & "][TRYFAIL] method=" & methodName &
                    " space=" & attempt.Name &
                    " kp1=" & kp1.ToString() &
                    " kp2=" & kp2.ToString() &
                    " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Sub DeleteDimensionBestEffort(dimObj As Dimension)
            If dimObj Is Nothing Then Return
            Try
                dimObj.Delete()
            Catch
            End Try
        End Sub

        Private Function TryRelocateDimensionToSheetRange(dimObj As Dimension,
                                                          viewInfo As DVGeom2ViewInfo,
                                                          name As String,
                                                          placementSheetX As Double,
                                                          placementSheetY As Double,
                                                          expected As Double,
                                                          orientation As String) As Boolean
            If dimObj Is Nothing Then Return False
            For Each keyPointIndex As Integer In New Integer() {0, 1, 2}
                Try
                    CallByName(dimObj, "SetKeyPoint", CallType.Method, keyPointIndex, placementSheetX, placementSheetY, 0.0R)
                    Log("[DIMPATTERN][CREATE][RELOCATE][SETKEYPOINT] name=" & name &
                        " index=" & keyPointIndex.ToString(CultureInfo.InvariantCulture) &
                        " point=(" & Fmt(placementSheetX) & ";" & Fmt(placementSheetY) & ")")
                    If CreatedDimensionRangeSafe(dimObj, viewInfo, name, expected, orientation, requireSheetRange:=True) Then
                        Log("[DIMPATTERN][CREATE][RELOCATE][OK] name=" & name &
                            " index=" & keyPointIndex.ToString(CultureInfo.InvariantCulture))
                        Return True
                    End If
                Catch ex As Exception
                    Log("[DIMPATTERN][CREATE][RELOCATE][FAIL] name=" & name &
                        " index=" & keyPointIndex.ToString(CultureInfo.InvariantCulture) &
                        " message=" & OneLine(ex.Message))
                End Try
            Next
            Log("[DIMPATTERN][CREATE][RELOCATE][FAIL] name=" & name & " reason=no_keypoint_produced_sheet_safe_range")
            Return False
        End Function

        Private Function CreatedDimensionRangeSafe(dimObj As Dimension, viewInfo As DVGeom2ViewInfo, name As String, Optional expected As Double = Double.NaN, Optional orientation As String = "", Optional requireSheetRange As Boolean = False) As Boolean
            If dimObj Is Nothing OrElse viewInfo Is Nothing Then Return False
            Try
                Dim x1 As Double = 0.0R
                Dim y1 As Double = 0.0R
                Dim x2 As Double = 0.0R
                Dim y2 As Double = 0.0R
                dimObj.Range(x1, y1, x2, y2)
                Dim minX = Math.Min(x1, x2)
                Dim maxX = Math.Max(x1, x2)
                Dim minY = Math.Min(y1, y2)
                Dim maxY = Math.Max(y1, y2)
                Dim width = maxX - minX
                Dim height = maxY - minY

                Dim sheetSafe As Boolean = False
                If viewInfo.SheetMinX.HasValue AndAlso viewInfo.SheetMaxX.HasValue AndAlso viewInfo.SheetMinY.HasValue AndAlso viewInfo.SheetMaxY.HasValue Then
                    Dim mx As Double = Math.Max((viewInfo.SheetMaxX.Value - viewInfo.SheetMinX.Value) * 0.75R, 0.04R)
                    Dim my As Double = Math.Max((viewInfo.SheetMaxY.Value - viewInfo.SheetMinY.Value) * 1.5R, 0.04R)
                    sheetSafe = minX >= viewInfo.SheetMinX.Value - mx AndAlso maxX <= viewInfo.SheetMaxX.Value + mx AndAlso
                                minY >= viewInfo.SheetMinY.Value - my AndAlso maxY <= viewInfo.SheetMaxY.Value + my AndAlso
                                width <= Math.Max(viewInfo.SheetMaxX.Value - viewInfo.SheetMinX.Value, 0.001R) * 3.0R AndAlso
                                height <= Math.Max(viewInfo.SheetMaxY.Value - viewInfo.SheetMinY.Value, 0.001R) * 5.0R
                End If

                Dim rawSafe As Boolean = False
                If viewInfo.RawMinX.HasValue AndAlso viewInfo.RawMaxX.HasValue AndAlso viewInfo.RawMinY.HasValue AndAlso viewInfo.RawMaxY.HasValue Then
                    Dim mx As Double = Math.Max((viewInfo.RawMaxX.Value - viewInfo.RawMinX.Value) * 0.35R, 0.04R)
                    Dim my As Double = Math.Max((viewInfo.RawMaxY.Value - viewInfo.RawMinY.Value) * 0.6R, 0.04R)
                    rawSafe = minX >= viewInfo.RawMinX.Value - mx AndAlso maxX <= viewInfo.RawMaxX.Value + mx AndAlso
                              minY >= viewInfo.RawMinY.Value - my AndAlso maxY <= viewInfo.RawMaxY.Value + my AndAlso
                              width <= Math.Max(viewInfo.RawMaxX.Value - viewInfo.RawMinX.Value, 0.001R) * 2.0R AndAlso
                              height <= Math.Max(viewInfo.RawMaxY.Value - viewInfo.RawMinY.Value, 0.001R) * 3.0R
                End If

                Dim shapeSafe As Boolean = True
                If Not Double.IsNaN(expected) AndAlso expected > 0.0R Then
                    If String.Equals(orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                        shapeSafe = width <= Math.Max(expected + 0.08R, expected * 1.25R) AndAlso
                                    height <= Math.Max(0.12R, expected * 2.0R)
                    ElseIf String.Equals(orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                        shapeSafe = height <= Math.Max(expected + 0.08R, expected * 1.5R) AndAlso
                                    width <= Math.Max(0.08R, expected * 2.0R)
                    End If
                End If

                Dim ok = If(requireSheetRange, sheetSafe, (sheetSafe OrElse rawSafe)) AndAlso shapeSafe
                Log("[DIMPATTERN][CREATE][RANGE] name=" & name &
                    " range=(" & Fmt(minX) & ";" & Fmt(minY) & ")-(" & Fmt(maxX) & ";" & Fmt(maxY) & ")" &
                    " width=" & Fmt(width) &
                    " height=" & Fmt(height) &
                    " sheetSafe=" & sheetSafe.ToString() &
                    " rawSafe=" & rawSafe.ToString() &
                    " shapeSafe=" & shapeSafe.ToString() &
                    " requireSheetRange=" & requireSheetRange.ToString() &
                    " ok=" & ok.ToString())
                If Not ok Then Log("[DIMPATTERN][CREATE][REJECT] name=" & name & " reason=created_dimension_range_not_near_view")
                Return ok
            Catch ex As Exception
                Log("[DIMPATTERN][CREATE][RANGE][FAIL] name=" & name & " message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function ResolvePlanEndpoint(plan As HolePatternDimensionPlan,
                                             pd As PlannedDimension,
                                             isFrom As Boolean,
                                             ByRef obj As Object,
                                             ByRef keyPoint As Boolean,
                                             ByRef sheetX As Double,
                                             ByRef sheetY As Double) As Boolean
            Dim role = If(isFrom, pd.FromRole, pd.ToRole)
            Dim hole = ResolveHole(plan, role, pd, isFrom)
            If hole IsNot Nothing AndAlso hole.SourceCircle IsNot Nothing Then
                obj = hole.SourceCircle.SourceCircleObject
                keyPoint = True
                sheetX = hole.SheetCenterX
                sheetY = hole.SheetCenterY
                Return obj IsNot Nothing
            End If

            Dim ref = ResolveReference(plan, role)
            If ref IsNot Nothing AndAlso ref.Line IsNot Nothing Then
                obj = ref.Line.SourceLineObject
                keyPoint = False
                sheetX = If(String.Equals(ref.Orientation, "vertical", StringComparison.OrdinalIgnoreCase), ref.SheetCoordinate, If(pd.SourceHoles.Count > 0, pd.SourceHoles(0).SheetCenterX, 0.0R))
                sheetY = If(String.Equals(ref.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase), ref.SheetCoordinate, If(pd.SourceHoles.Count > 0, pd.SourceHoles(0).SheetCenterY, 0.0R))
                Return obj IsNot Nothing
            End If
            Return False
        End Function

        Private Function ResolveHole(plan As HolePatternDimensionPlan, role As String, pd As PlannedDimension, isFrom As Boolean) As HoleInfo
            If role IsNot Nothing AndAlso role.StartsWith("Hole", StringComparison.OrdinalIgnoreCase) Then
                Dim idxText = role.Substring(4)
                Dim idx As Integer
                If Integer.TryParse(idxText, idx) Then Return plan.Holes.FirstOrDefault(Function(h) h.CircleIndex = idx)
            End If
            If role IsNot Nothing AndAlso (role.StartsWith("Row", StringComparison.OrdinalIgnoreCase) OrElse role.StartsWith("Column", StringComparison.OrdinalIgnoreCase)) Then
                If pd.SourceHoles.Count = 1 Then Return pd.SourceHoles(0)
                If pd.SourceHoles.Count >= 2 Then Return If(isFrom, pd.SourceHoles(0), pd.SourceHoles(1))
            End If
            Return Nothing
        End Function

        Private Function ResolveReference(plan As HolePatternDimensionPlan, role As String) As PatternReferenceCandidate
            Select Case role
                Case "FoldOuterLeftRef" : Return plan.References.FoldOuterLeftRef
                Case "FoldBodyLeftRef" : Return plan.References.FoldBodyLeftRef
                Case "BodyTopRef" : Return plan.References.BodyTopRef
                Case "BodyBottomRef" : Return plan.References.BodyBottomRef
                Case "FoldTopRef" : Return plan.References.FoldTopRef
                Case "FoldBottomRef" : Return plan.References.FoldBottomRef
                Case "PatternLeftRef" : Return plan.References.PatternLeftRef
                Case "PatternRightRef" : Return plan.References.PatternRightRef
                Case "PatternTopRef" : Return plan.References.PatternTopRef
                Case "PatternBottomRef" : Return plan.References.PatternBottomRef
                Case "TotalLeftRef" : Return plan.References.TotalLeftRef
                Case "TotalRightRef" : Return plan.References.TotalRightRef
                Case "TotalTopRef" : Return plan.References.TotalTopRef
                Case "TotalBottomRef" : Return plan.References.TotalBottomRef
                Case Else : Return Nothing
            End Select
        End Function

        Private Shared Function NumericSuffix(value As String) As String
            If String.IsNullOrWhiteSpace(value) Then Return ""
            Dim parts = value.Split("_"c)
            Return parts(parts.Length - 1)
        End Function

        Private Function AnalyzePattern(viewInfo As DVGeom2ViewInfo,
                                        lines As List(Of DVGeom2LineInfo),
                                        circles As List(Of DVGeom2CircleInfo)) As DimHolePatternInfo
            Log("[DIMPATTERN][SYMM][ENTER]")
            Log("[DIMPATTERN][SYMM][CIRCLES] total=" & circles.Count.ToString(CultureInfo.InvariantCulture))
            Dim pattern As New DimHolePatternInfo With {.ViewName = viewInfo.ViewName, .CircleCount = circles.Count}
            If circles.Count = 0 Then
                pattern.Reason = "no_usable_circles"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If

            Dim diameterGroups = GroupByValue(circles.Select(Function(c) c.RawDiameter).ToList(), GroupTolerance)
            Log("[DIMPATTERN][SYMM][DIAM_GROUPS] groups=" & diameterGroups.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(diameterGroups))
            Dim xGroups = GroupByValue(circles.Select(Function(c) c.RawCenterX).ToList(), GroupTolerance)
            Dim yGroups = GroupByValue(circles.Select(Function(c) c.RawCenterY).ToList(), GroupTolerance)
            Log("[DIMPATTERN][SYMM][X_GROUPS] count=" & xGroups.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(xGroups))
            Log("[DIMPATTERN][SYMM][Y_GROUPS] count=" & yGroups.Count.ToString(CultureInfo.InvariantCulture) & " values=" & FormatValues(yGroups))

            If diameterGroups.Count <> 1 Then
                pattern.Reason = "diameters_not_equal"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If
            If xGroups.Count <> 3 OrElse yGroups.Count <> 2 Then
                pattern.Reason = "expected_3_columns_2_rows"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If

            Dim bottomY = yGroups.Min()
            Dim topY = yGroups.Max()
            pattern.SymmetryY = (topY + bottomY) / 2.0R
            Dim topDist = Math.Abs(topY - pattern.SymmetryY)
            Dim bottomDist = Math.Abs(pattern.SymmetryY - bottomY)
            Dim axisOk = Math.Abs(topDist - bottomDist) <= GroupTolerance
            Log("[DIMPATTERN][SYMM][AXIS] symmetryY=" & Fmt(pattern.SymmetryY) & " ok=" & axisOk.ToString())
            If Not axisOk Then
                pattern.Reason = "rows_not_symmetric"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If

            pattern.DiameterRaw = diameterGroups(0)
            pattern.TopRow = circles.Where(Function(c) Math.Abs(c.RawCenterY - topY) <= GroupTolerance).OrderBy(Function(c) c.RawCenterX).ToList()
            pattern.BottomRow = circles.Where(Function(c) Math.Abs(c.RawCenterY - bottomY) <= GroupTolerance).OrderBy(Function(c) c.RawCenterX).ToList()
            Log("[DIMPATTERN][ROW][TOP] count=" & pattern.TopRow.Count.ToString(CultureInfo.InvariantCulture) & " centers=" & FormatCircleCenters(pattern.TopRow))
            Log("[DIMPATTERN][ROW][BOTTOM] count=" & pattern.BottomRow.Count.ToString(CultureInfo.InvariantCulture) & " centers=" & FormatCircleCenters(pattern.BottomRow))
            For i As Integer = 0 To pattern.TopRow.Count - 1
                Log("[DIMPATTERN][ROW][TOP][SORTED] idx=" & (i + 1).ToString(CultureInfo.InvariantCulture) & " x=" & Fmt(pattern.TopRow(i).RawCenterX))
            Next
            If pattern.TopRow.Count <> 3 OrElse pattern.BottomRow.Count <> 3 Then
                pattern.Reason = "rows_not_3x3"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If

            SelectReferences(viewInfo, lines, pattern)
            If pattern.LeftRefVertical Is Nothing OrElse pattern.RightRefVertical Is Nothing OrElse pattern.TopRefHorizontal Is Nothing Then
                pattern.Reason = "missing_outer_references"
                Log("[DIMPATTERN][SYMM][RESULT] symmetric=False reason=" & pattern.Reason)
                Return pattern
            End If

            Dim leftRefX = LineX(pattern.LeftRefVertical)
            Dim rightRefX = LineX(pattern.RightRefVertical)
            Dim topRefY = LineY(pattern.TopRefHorizontal)
            pattern.ChainD1 = pattern.TopRow(0).RawCenterX - leftRefX
            pattern.ChainD2 = pattern.TopRow(1).RawCenterX - pattern.TopRow(0).RawCenterX
            pattern.ChainD3 = pattern.TopRow(2).RawCenterX - pattern.TopRow(1).RawCenterX
            pattern.ChainD4 = rightRefX - pattern.TopRow(2).RawCenterX
            pattern.TopRowYDim = Math.Abs(topRefY - topY)
            pattern.NoteText = circles.Count.ToString(CultureInfo.InvariantCulture) & "x Ø" & FmtMm(pattern.DiameterRaw)
            Log("[DIMPATTERN][CHAINX] d1=" & Fmt(pattern.ChainD1) & " d2=" & Fmt(pattern.ChainD2) & " d3=" & Fmt(pattern.ChainD3) & " d4=" & Fmt(pattern.ChainD4))
            Log("[DIMPATTERN][YDIM] topRowY=" & Fmt(topY) & " refY=" & Fmt(topRefY) & " value=" & Fmt(pattern.TopRowYDim))

            pattern.Symmetric = True
            pattern.Reason = "symmetric_3x2_equal_diameter_pattern"
            Log("[DIMPATTERN][SYMM][RESULT] symmetric=True reason=" & pattern.Reason)
            Return pattern
        End Function

        Private Sub SelectReferences(viewInfo As DVGeom2ViewInfo, lines As List(Of DVGeom2LineInfo), pattern As DimHolePatternInfo)
            Dim verticals = lines.Where(Function(l) String.Equals(l.Orientation, "vertical", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()
            Dim horizontals = lines.Where(Function(l) String.Equals(l.Orientation, "horizontal", StringComparison.OrdinalIgnoreCase) AndAlso l.RawLength >= MinReferenceLineLengthRaw).ToList()
            If verticals.Count > 0 Then
                pattern.LeftRefVertical = verticals.OrderBy(Function(l) LineX(l)).ThenByDescending(Function(l) l.RawLength).FirstOrDefault()
                pattern.RightRefVertical = verticals.OrderByDescending(Function(l) LineX(l)).ThenByDescending(Function(l) l.RawLength).FirstOrDefault()
            End If
            If horizontals.Count > 0 Then
                pattern.TopRefHorizontal = horizontals.OrderByDescending(Function(l) LineY(l)).ThenByDescending(Function(l) l.RawLength).FirstOrDefault()
            End If
            If pattern.LeftRefVertical IsNot Nothing Then
                Log("[DIMPATTERN][REF][LEFT] lineIdx=" & pattern.LeftRefVertical.LineIndex.ToString(CultureInfo.InvariantCulture) & " x=" & Fmt(LineX(pattern.LeftRefVertical)) & " reason=outer_left_vertical")
            End If
            If pattern.RightRefVertical IsNot Nothing Then
                Log("[DIMPATTERN][REF][RIGHT] lineIdx=" & pattern.RightRefVertical.LineIndex.ToString(CultureInfo.InvariantCulture) & " x=" & Fmt(LineX(pattern.RightRefVertical)) & " reason=outer_right_vertical")
            End If
            If pattern.TopRefHorizontal IsNot Nothing Then
                Log("[DIMPATTERN][REF][TOP] lineIdx=" & pattern.TopRefHorizontal.LineIndex.ToString(CultureInfo.InvariantCulture) & " y=" & Fmt(LineY(pattern.TopRefHorizontal)) & " reason=outer_top_horizontal")
            End If
        End Sub

        Private Sub CreatePatternAnnotations(draftDoc As DraftDocument, viewInfo As DVGeom2ViewInfo, pattern As DimHolePatternInfo, result As DimPatternResult)
            Log("[DIMPATTERN][AXISLINE][TRY] method=Sheet.CenterLines.Add")
            result.AxisOk = TryCreateAxisLine(viewInfo, pattern)
            Log("[DIMPATTERN][NOTE][TRY] text=""" & pattern.NoteText & """ targetCircle=" & pattern.TopRow(0).CircleIndex.ToString(CultureInfo.InvariantCulture))
            result.NoteOk = TryCreatePatternNote(viewInfo, pattern)

            Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
            If sheet Is Nothing Then
                Log("[DIMPATTERN][CHAINX][FAIL] message=SheetObject missing")
                Log("[DIMPATTERN][YDIM][FAIL] message=SheetObject missing")
                Return
            End If

            Dim dims As Dimensions = Nothing
            Try
                Try : sheet.Activate() : Catch : End Try
                dims = CType(sheet.Dimensions, Dimensions)
            Catch ex As Exception
                Log("[DIMPATTERN][CHAINX][FAIL] message=Sheet.Dimensions " & OneLine(ex.Message))
                Log("[DIMPATTERN][YDIM][FAIL] message=Sheet.Dimensions " & OneLine(ex.Message))
                Return
            End Try

            Dim chainPlaceY = viewInfo.SheetMaxY.Value + ChainOffsetSheet
            Dim topRowSheetY = pattern.TopRow(0).SheetCenterY
            If TryCreateChainDim(dims, "DIM1", pattern.LeftRefVertical.SourceLineObject, pattern.TopRow(0).SourceCircleObject,
                                 LineX(pattern.LeftRefVertical), pattern.TopRow(0).RawCenterY,
                                 pattern.TopRow(0).RawCenterX, pattern.TopRow(0).RawCenterY,
                                 False, True, pattern.ChainD1, chainPlaceY - topRowSheetY) Then result.ChainOk += 1
            If TryCreateChainDim(dims, "DIM2", pattern.TopRow(0).SourceCircleObject, pattern.TopRow(1).SourceCircleObject,
                                 pattern.TopRow(0).RawCenterX, pattern.TopRow(0).RawCenterY,
                                 pattern.TopRow(1).RawCenterX, pattern.TopRow(1).RawCenterY,
                                 True, True, pattern.ChainD2, chainPlaceY - topRowSheetY) Then result.ChainOk += 1
            If TryCreateChainDim(dims, "DIM3", pattern.TopRow(1).SourceCircleObject, pattern.TopRow(2).SourceCircleObject,
                                 pattern.TopRow(1).RawCenterX, pattern.TopRow(1).RawCenterY,
                                 pattern.TopRow(2).RawCenterX, pattern.TopRow(2).RawCenterY,
                                 True, True, pattern.ChainD3, chainPlaceY - topRowSheetY) Then result.ChainOk += 1
            If TryCreateChainDim(dims, "DIM4", pattern.TopRow(2).SourceCircleObject, pattern.RightRefVertical.SourceLineObject,
                                 pattern.TopRow(2).RawCenterX, pattern.TopRow(2).RawCenterY,
                                 LineX(pattern.RightRefVertical), pattern.TopRow(2).RawCenterY,
                                 True, False, pattern.ChainD4, chainPlaceY - topRowSheetY) Then result.ChainOk += 1

            Dim yPlaceX = viewInfo.SheetMinX.Value - YDimOffsetSheet
            Dim topRefY = LineY(pattern.TopRefHorizontal)
            Dim yTrack = yPlaceX - pattern.TopRow(0).SheetCenterX
            result.YOk = TryCreateYDim(dims, pattern.TopRefHorizontal.SourceLineObject, pattern.TopRow(0).SourceCircleObject,
                                       pattern.TopRow(0).RawCenterX, topRefY,
                                       pattern.TopRow(0).RawCenterX, pattern.TopRow(0).RawCenterY,
                                       pattern.TopRowYDim, yTrack)
            Try : draftDoc.UpdateAll(True) : Catch : End Try
        End Sub

        Private Function TryCreateAxisLine(viewInfo As DVGeom2ViewInfo, pattern As DimHolePatternInfo) As Boolean
            Try
                Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
                If sheet Is Nothing Then Throw New InvalidOperationException("SheetObject missing")
                Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
                If dv Is Nothing Then Throw New InvalidOperationException("ViewObject missing")
                Dim x1 As Double = -9999.0R
                Dim y1 As Double = -9999.0R
                Dim x2 As Double = -9999.0R
                Dim y2 As Double = -9999.0R
                dv.ViewToSheet(LineX(pattern.LeftRefVertical) - 0.02R, pattern.SymmetryY, x1, y1)
                dv.ViewToSheet(LineX(pattern.RightRefVertical) + 0.02R, pattern.SymmetryY, x2, y2)
                Dim centerLines As Object = sheet.CenterLines
                Dim axisObj = CallByName(centerLines, "Add", CallType.Method, x1, y1, 0.0R, x2, y2, 0.0R)
                If axisObj Is Nothing Then Throw New InvalidOperationException("CenterLines.Add returned Nothing")
                Log("[DIMPATTERN][AXISLINE][OK] method=Sheet.CenterLines.Add")
                Return True
            Catch ex As Exception
                Log("[DIMPATTERN][AXISLINE][FAIL] method=Sheet.CenterLines.Add message=" & OneLine(ex.Message))
                Return TryCreateAxisLineFallback(viewInfo, pattern)
            End Try
        End Function

        Private Function TryCreateAxisLineFallback(viewInfo As DVGeom2ViewInfo, pattern As DimHolePatternInfo) As Boolean
            Try
                Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
                Dim dv As DrawingView = TryCast(viewInfo.ViewObject, DrawingView)
                If sheet Is Nothing OrElse dv Is Nothing Then Throw New InvalidOperationException("Sheet/View missing")
                Dim x1 As Double = -9999.0R
                Dim y1 As Double = -9999.0R
                Dim x2 As Double = -9999.0R
                Dim y2 As Double = -9999.0R
                dv.ViewToSheet(LineX(pattern.LeftRefVertical) - 0.02R, pattern.SymmetryY, x1, y1)
                dv.ViewToSheet(LineX(pattern.RightRefVertical) + 0.02R, pattern.SymmetryY, x2, y2)
                Dim lineObj = sheet.Lines2d.AddBy2Points(x1, y1, x2, y2)
                If lineObj Is Nothing Then Throw New InvalidOperationException("Lines2d.AddBy2Points returned Nothing")
                Log("[DIMPATTERN][AXISLINE][FALLBACK] reason=Sheet.CenterLines.Add_failed method=Sheet.Lines2d.AddBy2Points")
                Log("[DIMPATTERN][AXISLINE][OK] method=Sheet.Lines2d.AddBy2Points")
                Return True
            Catch ex As Exception
                Log("[DIMPATTERN][AXISLINE][FAIL] method=Sheet.Lines2d.AddBy2Points message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreatePatternNote(viewInfo As DVGeom2ViewInfo, pattern As DimHolePatternInfo) As Boolean
            Try
                Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
                If sheet Is Nothing Then Throw New InvalidOperationException("SheetObject missing")
                Dim balloons As Object = sheet.Balloons
                Dim target = pattern.TopRow(0).SourceCircleObject
                Dim bx As Double = pattern.TopRow(0).SheetCenterX - 0.045R
                Dim by As Double = pattern.TopRow(0).SheetCenterY + 0.035R
                Dim balloon = CallByName(balloons, "AddByTerminator", CallType.Method, target, bx, by, 0.0R, True)
                If balloon Is Nothing Then Throw New InvalidOperationException("Balloons.AddByTerminator returned Nothing")
                Try : CallByName(balloon, "BalloonText", CallType.Let, pattern.NoteText) : Catch : End Try
                Try : CallByName(balloon, "BalloonDisplayedText", CallType.Let, pattern.NoteText) : Catch : End Try
                Log("[DIMPATTERN][NOTE][OK] method=Sheet.Balloons.AddByTerminator")
                Return True
            Catch ex As Exception
                Log("[DIMPATTERN][NOTE][FAIL] method=Sheet.Balloons.AddByTerminator message=" & OneLine(ex.Message))
                If TryCreatePatternTextWithoutLeader(viewInfo, pattern) Then
                    Log("[DIMPATTERN][NOTE][PARTIAL] reason=text_without_leader")
                End If
                Return False
            End Try
        End Function

        Private Function TryCreatePatternTextWithoutLeader(viewInfo As DVGeom2ViewInfo, pattern As DimHolePatternInfo) As Boolean
            Try
                Dim sheet As Sheet = TryCast(viewInfo.SheetObject, Sheet)
                If sheet Is Nothing Then Throw New InvalidOperationException("SheetObject missing")
                Dim x = pattern.TopRow(0).SheetCenterX - 0.045R
                Dim y = pattern.TopRow(0).SheetCenterY + 0.035R
                Dim tb As Object = Nothing
                Try : tb = sheet.TextBoxes.Add(x, y, pattern.NoteText) : Catch : End Try
                If tb Is Nothing Then tb = CallByName(sheet.TextBoxes, "Add", CallType.Method, x, y, 0.0R, pattern.NoteText)
                If tb Is Nothing Then Throw New InvalidOperationException("TextBoxes.Add returned Nothing")
                Return True
            Catch ex As Exception
                Log("[DIMPATTERN][NOTE][FAIL] method=Sheet.TextBoxes.Add message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreateChainDim(dims As Dimensions,
                                           name As String,
                                           obj1 As Object,
                                           obj2 As Object,
                                           x1 As Double,
                                           y1 As Double,
                                           x2 As Double,
                                           y2 As Double,
                                           kp1 As Boolean,
                                           kp2 As Boolean,
                                           expected As Double,
                                           preferredTrack As Double) As Boolean
            Log("[DIMPATTERN][CHAINX][" & name & "][TRY] expected=" & Fmt(expected))
            Try
                If dims Is Nothing Then Throw New InvalidOperationException("Dimensions missing")
                If obj1 Is Nothing OrElse obj2 Is Nothing Then Throw New InvalidOperationException("dimension source object missing")
                Dim d As Dimension = dims.AddDistanceBetweenObjects(obj1, x1, y1, 0.0R, kp1, obj2, x2, y2, 0.0R, kp2)
                If d Is Nothing Then Throw New InvalidOperationException("AddDistanceBetweenObjects returned Nothing")
                ApplyTrackDistance(d, preferredTrack)
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - expected))
                Dim ok = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                If ok Then
                    Log("[DIMPATTERN][CHAINX][" & name & "][OK] value=" & Fmt(value))
                Else
                    Log("[DIMPATTERN][CHAINX][" & name & "][FAIL] message=value_mismatch value=" & Fmt(value) & " expected=" & Fmt(expected) & " diff=" & Fmt(diff))
                End If
                Log("[DIMPATTERN][VERIFY][DIM] name=CHAINX_" & name & " value=" & Fmt(value) & " expected=" & Fmt(expected) & " diff=" & Fmt(diff) & " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMPATTERN][CHAINX][" & name & "][FAIL] message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Function TryCreateYDim(dims As Dimensions,
                                       obj1 As Object,
                                       obj2 As Object,
                                       x1 As Double,
                                       y1 As Double,
                                       x2 As Double,
                                       y2 As Double,
                                       expected As Double,
                                       preferredTrack As Double) As Boolean
            Log("[DIMPATTERN][YDIM][TRY] expected=" & Fmt(expected))
            Try
                If dims Is Nothing Then Throw New InvalidOperationException("Dimensions missing")
                If obj1 Is Nothing OrElse obj2 Is Nothing Then Throw New InvalidOperationException("dimension source object missing")
                Dim d As Dimension = dims.AddDistanceBetweenObjects(obj1, x1, y1, 0.0R, False, obj2, x2, y2, 0.0R, True)
                If d Is Nothing Then Throw New InvalidOperationException("AddDistanceBetweenObjects returned Nothing")
                ApplyTrackDistance(d, preferredTrack)
                Dim value = ReadDimensionValue(d)
                Dim diff = If(Double.IsNaN(value), Double.NaN, Math.Abs(value - expected))
                Dim ok = Not Double.IsNaN(diff) AndAlso diff <= ValueTolerance
                If ok Then
                    Log("[DIMPATTERN][YDIM][OK] value=" & Fmt(value))
                Else
                    Log("[DIMPATTERN][YDIM][FAIL] message=value_mismatch value=" & Fmt(value) & " expected=" & Fmt(expected) & " diff=" & Fmt(diff))
                End If
                Log("[DIMPATTERN][VERIFY][DIM] name=YDIM value=" & Fmt(value) & " expected=" & Fmt(expected) & " diff=" & Fmt(diff) & " ok=" & ok.ToString())
                Return ok
            Catch ex As Exception
                Log("[DIMPATTERN][YDIM][FAIL] message=" & OneLine(ex.Message))
                Return False
            End Try
        End Function

        Private Sub ApplyTrackDistance(dimObj As Dimension, preferredTrack As Double)
            If dimObj Is Nothing Then Return
            Try
                dimObj.TrackDistance = preferredTrack
            Catch ex As Exception
                Log("[DIMPATTERN][PLACE][WARN] method=TrackDistance message=" & OneLine(ex.Message))
            End Try
            Try : CallByName(dimObj, "CoordinateTextPosition", CallType.Let, 1) : Catch : End Try
            Try : CallByName(dimObj, "TextPosition", CallType.Let, 1) : Catch : End Try
            Try : CallByName(dimObj, "SetTextOffsets", CallType.Method, 0.0R, 0.0R) : Catch : End Try
        End Sub

        Private Function TryOrganizeDimensionOutsideBody(dimObj As Dimension,
                                                        viewInfo As DVGeom2ViewInfo,
                                                        pd As PlannedDimension,
                                                        preferredTrack As Double) As Boolean
            If dimObj Is Nothing OrElse viewInfo Is Nothing OrElse pd Is Nothing Then Return False
            If Not (viewInfo.SheetMinX.HasValue AndAlso viewInfo.SheetMaxX.HasValue AndAlso viewInfo.SheetMinY.HasValue AndAlso viewInfo.SheetMaxY.HasValue) Then Return True

            Dim baseAbs = Math.Abs(preferredTrack)
            Dim viewW = Math.Max(viewInfo.SheetMaxX.Value - viewInfo.SheetMinX.Value, 0.001R)
            Dim viewH = Math.Max(viewInfo.SheetMaxY.Value - viewInfo.SheetMinY.Value, 0.001R)
            Dim stepGap = Math.Max(0.006R, Math.Min(viewW, viewH) * 0.16R)
            Dim minOffset = Math.Max(baseAbs, stepGap)
            Dim candidates As New List(Of Double)()
            AddTrackCandidate(candidates, preferredTrack)
            AddTrackCandidate(candidates, Math.Sign(If(preferredTrack = 0.0R, 1.0R, preferredTrack)) * minOffset)
            AddTrackCandidate(candidates, -Math.Sign(If(preferredTrack = 0.0R, 1.0R, preferredTrack)) * minOffset)
            For i As Integer = 1 To 8
                Dim dist = minOffset + stepGap * CDbl(i)
                AddTrackCandidate(candidates, dist)
                AddTrackCandidate(candidates, -dist)
            Next

            Dim fallbackTrack = preferredTrack
            Dim fallbackScore As Double = Double.NegativeInfinity
            For Each tr In candidates
                ApplyTrackDistance(dimObj, tr)
                Dim rx1 As Double = 0.0R, ry1 As Double = 0.0R, rx2 As Double = 0.0R, ry2 As Double = 0.0R
                If Not TryReadDimensionRange(dimObj, rx1, ry1, rx2, ry2) Then Continue For
                Dim ok = DimensionRangeOutsideBody(viewInfo, pd, rx1, ry1, rx2, ry2)
                Dim score = DimensionOutsideScore(viewInfo, pd, rx1, ry1, rx2, ry2)
                If score > fallbackScore Then
                    fallbackScore = score
                    fallbackTrack = tr
                End If
                Log("[DIMPATTERN][PLACE][TRY] name=" & pd.Name &
                    " track=" & Fmt(tr) &
                    " range=(" & Fmt(Math.Min(rx1, rx2)) & ";" & Fmt(Math.Min(ry1, ry2)) & ")-(" & Fmt(Math.Max(rx1, rx2)) & ";" & Fmt(Math.Max(ry1, ry2)) & ")" &
                    " outsideBody=" & ok.ToString())
                If ok Then
                    Try : CallByName(dimObj, "BringToFront", CallType.Method) : Catch : End Try
                    Return True
                End If
            Next
            ApplyTrackDistance(dimObj, fallbackTrack)
            Log("[DIMPATTERN][PLACE][FAIL] name=" & pd.Name &
                " restoredTrack=" & Fmt(fallbackTrack) &
                " bestScore=" & Fmt(fallbackScore))
            Return False
        End Function

        Private Sub AddTrackCandidate(values As List(Of Double), value As Double)
            If values Is Nothing Then Return
            If values.Any(Function(v) Math.Abs(v - value) <= 0.0000001R) Then Return
            values.Add(value)
        End Sub

        Private Function TryReadDimensionRange(dimObj As Dimension,
                                               ByRef x1 As Double,
                                               ByRef y1 As Double,
                                               ByRef x2 As Double,
                                               ByRef y2 As Double) As Boolean
            Try
                dimObj.Range(x1, y1, x2, y2)
                Return True
            Catch
                Return False
            End Try
        End Function

        Private Function DimensionRangeOutsideBody(viewInfo As DVGeom2ViewInfo,
                                                   pd As PlannedDimension,
                                                   x1 As Double,
                                                   y1 As Double,
                                                   x2 As Double,
                                                   y2 As Double) As Boolean
            Dim minX = Math.Min(x1, x2)
            Dim maxX = Math.Max(x1, x2)
            Dim minY = Math.Min(y1, y2)
            Dim maxY = Math.Max(y1, y2)
            Dim margin = 0.0015R
            If String.Equals(pd.Orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                Dim wantsBelow = pd.PlacementSheetY < (viewInfo.SheetMinY.Value + viewInfo.SheetMaxY.Value) / 2.0R
                If wantsBelow Then Return minY <= viewInfo.SheetMinY.Value - margin
                Return maxY >= viewInfo.SheetMaxY.Value + margin
            End If
            If String.Equals(pd.Orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                Dim wantsRight = pd.PlacementSheetX > (viewInfo.SheetMinX.Value + viewInfo.SheetMaxX.Value) / 2.0R
                If wantsRight Then Return maxX >= viewInfo.SheetMaxX.Value + margin
                Return minX <= viewInfo.SheetMinX.Value - margin
            End If
            Return True
        End Function

        Private Function DimensionOutsideScore(viewInfo As DVGeom2ViewInfo,
                                               pd As PlannedDimension,
                                               x1 As Double,
                                               y1 As Double,
                                               x2 As Double,
                                               y2 As Double) As Double
            Dim minX = Math.Min(x1, x2)
            Dim maxX = Math.Max(x1, x2)
            Dim minY = Math.Min(y1, y2)
            Dim maxY = Math.Max(y1, y2)
            If String.Equals(pd.Orientation, "H", StringComparison.OrdinalIgnoreCase) Then
                Dim wantsBelow = pd.PlacementSheetY < (viewInfo.SheetMinY.Value + viewInfo.SheetMaxY.Value) / 2.0R
                Return If(wantsBelow, viewInfo.SheetMinY.Value - minY, maxY - viewInfo.SheetMaxY.Value)
            End If
            If String.Equals(pd.Orientation, "V", StringComparison.OrdinalIgnoreCase) Then
                Dim wantsRight = pd.PlacementSheetX > (viewInfo.SheetMinX.Value + viewInfo.SheetMaxX.Value) / 2.0R
                Return If(wantsRight, maxX - viewInfo.SheetMaxX.Value, viewInfo.SheetMinX.Value - minX)
            End If
            Return 0.0R
        End Function

        Private Shared Function ReadDimensionValue(d As Dimension) As Double
            Try
                Return CDbl(d.Value)
            Catch
                Return Double.NaN
            End Try
        End Function

        Private Shared Function ReadDimensionValueObject(d As Object) As Double
            Try
                If d Is Nothing Then Return Double.NaN
                Return CDbl(CallByName(d, "Value", CallType.Get))
            Catch
                Return Double.NaN
            End Try
        End Function

        Private Function SelectCurrentView(lineSnapshot As DVGeom2Snapshot, circleSnapshot As DVGeom2CircleSnapshot) As DVGeom2ViewInfo
            If lineSnapshot Is Nothing Then Return Nothing
            Dim exact = lineSnapshot.Views.FirstOrDefault(Function(v) v IsNot Nothing AndAlso String.Equals(v.ViewName, circleSnapshot.ViewName, StringComparison.OrdinalIgnoreCase))
            If exact IsNot Nothing Then Return exact
            Return lineSnapshot.Views.Where(Function(v) v IsNot Nothing AndAlso v.UsableLines > 0 AndAlso v.HorizontalLines > 0 AndAlso v.VerticalLines > 0 AndAlso v.SheetMinX.HasValue AndAlso v.SheetMaxX.HasValue AndAlso v.SheetMinY.HasValue AndAlso v.SheetMaxY.HasValue).FirstOrDefault()
        End Function

        Private Sub Finish(result As DimPatternResult)
            If result.Plan IsNot Nothing AndAlso Not String.Equals(result.Reason, "pattern_plan_built", StringComparison.OrdinalIgnoreCase) AndAlso Not String.IsNullOrWhiteSpace(result.Reason) Then
                Log("[DIMPATTERN][SUMMARY] axisOk=" & result.AxisOk.ToString() &
                    " noteOk=" & result.NoteOk.ToString() &
                    " chainDimsOk=" & result.ChainOk.ToString(CultureInfo.InvariantCulture) &
                    " yDimOk=" & If(result.YOk, "1", "0") &
                    " failed=" & result.FailedCount.ToString(CultureInfo.InvariantCulture))
            ElseIf result.Plan IsNot Nothing Then
                Log("[DIMPATTERN][SUMMARY] type=" & result.Plan.PatternType.ToString() &
                    " holes=" & result.Plan.HoleCount.ToString(CultureInfo.InvariantCulture) &
                    " rows=" & result.Plan.Rows.Count.ToString(CultureInfo.InvariantCulture) &
                    " cols=" & result.Plan.Columns.Count.ToString(CultureInfo.InvariantCulture) &
                    " diameterGroups=" & result.Plan.DiameterGroups.Count.ToString(CultureInfo.InvariantCulture) &
                    " chainDims=" & result.Plan.ChainDimensionCount.ToString(CultureInfo.InvariantCulture) &
                    " yDims=" & result.Plan.YDimensionCount.ToString(CultureInfo.InvariantCulture) &
                    " diamDims=" & result.Plan.PlannedDiameterDimensions.Count.ToString(CultureInfo.InvariantCulture) &
                    " notes=" & result.Plan.PlannedAnnotations.Count.ToString(CultureInfo.InvariantCulture) &
                    " centerlines=" & result.Plan.PlannedCenterlines.Count.ToString(CultureInfo.InvariantCulture))
            Else
                Log("[DIMPATTERN][SUMMARY] symmetric=" & result.Symmetric.ToString() &
                    " chainOk=" & (result.ChainOk >= 4).ToString() &
                    " chainCount=" & result.ChainOk.ToString(CultureInfo.InvariantCulture) &
                    " noteOk=" & result.NoteOk.ToString() &
                    " axisOk=" & result.AxisOk.ToString() &
                    " yOk=" & result.YOk.ToString())
            End If
            Dim status = If(result.Success, "OK", If(result.Symmetric, "PARTIAL", "FAIL"))
            Log("[DIMPATTERN][RESULT] " & status & " reason=" & result.Reason)
            Log("[DIMPATTERN][END]")
            If _createLog IsNot Nothing Then result.CreateArtifactPath = WriteCreateArtifact(result.Plan)
        End Sub

        Private Shared Function GroupByValue(values As List(Of Double), tol As Double) As List(Of Double)
            Dim groups As New List(Of Double)()
            For Each v In values.OrderBy(Function(x) x)
                Dim idx = groups.FindIndex(Function(g) Math.Abs(g - v) <= tol)
                If idx < 0 Then
                    groups.Add(v)
                Else
                    groups(idx) = (groups(idx) + v) / 2.0R
                End If
            Next
            Return groups
        End Function

        Private Shared Function LineX(l As DVGeom2LineInfo) As Double
            Return (l.RawStartX + l.RawEndX) / 2.0R
        End Function

        Private Shared Function LineY(l As DVGeom2LineInfo) As Double
            Return (l.RawStartY + l.RawEndY) / 2.0R
        End Function

        Private Shared Function LineSheetX(l As DVGeom2LineInfo) As Double
            Return (l.SheetStartX + l.SheetEndX) / 2.0R
        End Function

        Private Shared Function LineSheetY(l As DVGeom2LineInfo) As Double
            Return (l.SheetStartY + l.SheetEndY) / 2.0R
        End Function

        Private Shared Function FormatValues(values As IEnumerable(Of Double)) As String
            Return String.Join(",", values.Select(Function(v) Fmt(v)).ToArray())
        End Function

        Private Shared Function FormatCircleCenters(circles As IEnumerable(Of DVGeom2CircleInfo)) As String
            Return String.Join(" ", circles.Select(Function(c) "(" & Fmt(c.RawCenterX) & ";" & Fmt(c.RawCenterY) & ")").ToArray())
        End Function

        Private Shared Function FmtMm(rawMeters As Double) As String
            Return (rawMeters * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Fmt(v As Double) As String
            If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then Return "NaN"
            Return v.ToString("0.############", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function OneLine(value As String) As String
            Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
        End Function

        Private Sub Log(message As String)
            Try
                If _probeLog IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(message) AndAlso
                   (message.Contains("[DIMPATTERN][PROBE]") OrElse message.Contains("[DIMPATTERN][ANCHOR]") OrElse message.Contains("[DIMPATTERN][CREATE][RANGE]") OrElse message.Contains("[DIMPATTERN][CREATE][REJECT]") OrElse message.Contains("[DIMPATTERN][CREATE][RELOCATE]")) Then
                    _probeLog.AppendLine(message)
                End If
                If _createLog IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(message) Then
                    _createLog.AppendLine(message)
                End If
                If _log IsNot Nothing Then _log(message)
            Catch
            End Try
        End Sub
    End Class
End Namespace
