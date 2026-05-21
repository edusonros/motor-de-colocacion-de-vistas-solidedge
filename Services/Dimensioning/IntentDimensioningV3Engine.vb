Option Strict Off

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports SolidEdgeConstants
Imports SolidEdgeDraft
Imports SolidEdgeFrameworkSupport
Imports FrameworkDimension = SolidEdgeFrameworkSupport.Dimension

''' <summary>
''' Motor V3 de acotacion por intencion de fabricacion.
''' No barre toda la geometria: primero planifica cotas funcionales y solo despues emite COM.
''' </summary>
Friend NotInheritable Class IntentDimensioningV3Engine

    Private Const MinUsefulLineMm As Double = 8.0R
    Private Const MinHoleRadiusMm As Double = 3.5R
    Private Const DuplicateValueTolMm As Double = 0.05R
    Private Const MinLinearDistanceM As Double = 0.0005R

    Private Sub New()
    End Sub

    Private Enum IntentPlanKind
        OverallHorizontal
        OverallVertical
        LineLength
        HoleDiameter
        HoleToLeft
        HoleToBottom
        HoleSpacingHorizontal
        HoleSpacingVertical
        CutDepthVertical
        Radius
    End Enum

    Private NotInheritable Class IntentPlan
        Public Kind As IntentPlanKind
        Public ViewInfo As DrawingViewGeometryInfo
        Public Frame As ViewPlacementFrame
        Public Source1 As Object
        Public Source2 As Object
        Public P1 As Point2D
        Public P2 As Point2D
        Public ExpectedM As Double
        Public Priority As Integer
        Public Signature As String
        Public Label As String
        Public Prefix As String
        Public IsHorizontal As Boolean
    End Class

    Private NotInheritable Class CreatedIntentDimension
        Public Dimension As FrameworkDimension
        Public Plan As IntentPlan
    End Class

    Private NotInheritable Class PlacementCandidate
        Public Target As Double
        Public Side As DimensionSide
        Public Score As Integer
    End Class

    Private NotInheritable Class HoleInfo
        Public Circle As Object
        Public CxSheet As Double
        Public CySheet As Double
        Public RadiusM As Double
        Public DiameterMm As Integer
    End Class

    Friend Shared Sub Run(
        draft As DraftDocument,
        log As DimensionLogger,
        appLogger As Logger,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D))

        If norm Is Nothing Then norm = DimensioningNormConfig.DefaultConfig()
        log?.LogLine("[DIM][V3][ENTER] motor=intent_dimensioning_v3")

        Dim ctx As SolidEdgeContext = Nothing
        If Not SolidEdgeContext.TryCreate(draft, log, ctx) Then
            appLogger?.Log("[DIM][V3][SKIP] No se pudo crear contexto Solid Edge.")
            Return
        End If

        DrawingViewDimensionCreator.TryActivateTargetSheet(ctx.Draft, ctx.Sheet, log)

        Dim dims As Dimensions = Nothing
        Try
            dims = CType(ctx.Sheet.Dimensions, Dimensions)
        Catch ex As Exception
            log?.ComFail("Sheet.Dimensions", "Sheet", ex)
            Return
        End Try
        If dims Is Nothing Then Return

        Dim styleObj As Object = DrawingViewDimensionCreator.ResolveForcedStyleObject(ctx.Draft, ctx.Sheet, Nothing, log)
        DrawingViewDimensionCreator.TryApplyStyleToDimensionsCollection(dims, styleObj, log, "INTENT_V3")

        Dim views As List(Of DrawingView) = DraftViewCollector.CollectOrthogonalViews(ctx.Sheet, log, True)
        Dim infos As New List(Of DrawingViewGeometryInfo)()
        For i As Integer = 0 To views.Count - 1
            Dim info As DrawingViewGeometryInfo = DrawingViewGeometryReader.Read(views(i), i + 1, log)
            If info IsNot Nothing Then infos.Add(info)
        Next

        If infos.Count = 0 Then
            log?.LogLine("[DIM][V3][SUMMARY] views=0 planned=0 created=0")
            Return
        End If

        Dim frames As New Dictionary(Of DrawingViewGeometryInfo, ViewPlacementFrame)()
        For Each info In infos
            Dim fr As ViewPlacementFrame = Nothing
            If ViewPlacementFrame.TryCreateFromBaseViewSheetBox(info.Box, log, fr) AndAlso fr IsNot Nothing Then
                frames(info) = fr
            End If
        Next

        Dim plans As List(Of IntentPlan) = BuildPlans(infos, frames, norm, log)
        log?.LogLine("[DIM][V3][PLAN] total=" & plans.Count.ToString(CultureInfo.InvariantCulture))

        Dim sheetArea As BoundingBox2D = DimensionPlacementService.TryGetSheetWorkArea(ctx.Sheet, Sub(m) log?.LogLine(m))
        Dim zoneBoxes As List(Of BoundingBox2D) = BuildProtectedZoneBoxes(sheetArea, norm, protectedZones)

        Dim created As Integer = 0
        Dim failed As Integer = 0
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim createdDims As New List(Of CreatedIntentDimension)()
        For Each p In plans.OrderBy(Function(x) x.Priority).ThenBy(Function(x) x.Signature)
            If p Is Nothing Then Continue For
            If Not String.IsNullOrWhiteSpace(p.Signature) AndAlso Not seen.Add(p.Signature) Then
                log?.LogLine("[DIM][V3][SKIP] label=" & p.Label & " reason=plan_duplicate sig=" & p.Signature)
                Continue For
            End If

            Dim d As FrameworkDimension = Nothing
            If TryCreatePlan(ctx.Draft, ctx.Sheet, dims, styleObj, p, log, d) Then
                CompactPlaceDimension(d, p, ctx.Sheet, infos, createdDims, zoneBoxes, sheetArea, log)
                createdDims.Add(New CreatedIntentDimension With {.Dimension = d, .Plan = p})
                created += 1
                Dim diag = DimensionProductionDiagnostics.Diagnose(d, ctx.Draft, ctx.Sheet, p.ViewInfo.View, p.Label, If(p.ExpectedM > 0R, CType(p.ExpectedM, Double?), Nothing))
                DimensionProductionDiagnostics.LogValidate("V3", diag, log)
                If diag IsNot Nothing AndAlso Not diag.FinalResult Then
                    DimensionProductionRunSummary.ResultOk = False
                End If
            Else
                failed += 1
            End If
        Next
        ApplyAxisRelationsToCreatedDimensions(ctx.Sheet, createdDims, log)

        If norm.EnableKeypointValueDuplicateCleanup Then
            Dim removed As Integer = DimensionDuplicateCleanup.RemoveDuplicateDimensionsByValueAndKeypoints(ctx.Sheet, log, DuplicateValueTolMm)
            If removed > 0 Then log?.LogLine("[DIM][V3][DEDUP] removed=" & removed.ToString(CultureInfo.InvariantCulture))
            log?.LogLine("[DIM][V3][DEDUP][SKIP_VIEW_VALUE] V3 conserva cotas base por vista aunque repitan nominal.")
        End If

        If norm.EnableISO129Rules Then
            log?.LogLine("[DIM][V3][UNE129][SKIP] V3 usa colocacion compacta propia; no se aplica postproceso que empuja TrackDistance hacia fuera.")
        End If

        DimensionProductionRunSummary.DimsCreated = created
        DimensionProductionRunSummary.DimsFailed = failed
        If DimensionProductionRunSummary.StyleAppliedName = "" Then DimensionProductionRunSummary.StyleAppliedName = "U3,5"
        log?.LogLine("[DIM][V3][SUMMARY] views=" & infos.Count.ToString(CultureInfo.InvariantCulture) &
                     " planned=" & plans.Count.ToString(CultureInfo.InvariantCulture) &
                     " created=" & created.ToString(CultureInfo.InvariantCulture) &
                     " failed=" & failed.ToString(CultureInfo.InvariantCulture))
        appLogger?.Log("[DIM] Motor V3 por intencion finalizado.")
    End Sub

    Private Shared Function BuildPlans(
        infos As IList(Of DrawingViewGeometryInfo),
        frames As Dictionary(Of DrawingViewGeometryInfo, ViewPlacementFrame),
        norm As DimensioningNormConfig,
        log As DimensionLogger) As List(Of IntentPlan)

        Dim plans As New List(Of IntentPlan)()
        If infos Is Nothing OrElse frames Is Nothing Then Return plans

        Dim primary As DrawingViewGeometryInfo =
            infos.Where(Function(i) i IsNot Nothing AndAlso i.Extreme IsNot Nothing AndAlso Not IsFlatView(i.ViewName)).
                  OrderByDescending(Function(i) i.Box.Width * i.Box.Height).
                  FirstOrDefault()
        If primary Is Nothing Then
            primary = infos.Where(Function(i) i IsNot Nothing AndAlso i.Extreme IsNot Nothing).
                            OrderByDescending(Function(i) i.Box.Width * i.Box.Height).
                            FirstOrDefault()
        End If

        For Each info In infos.Where(Function(i) i IsNot Nothing AndAlso i.Extreme IsNot Nothing).
                               OrderByDescending(Function(i) If(i Is primary, 1, 0)).
                               ThenByDescending(Function(i) i.Box.Width * i.Box.Height)
            If info Is Nothing OrElse Not frames.ContainsKey(info) Then Continue For
            AddOverallPlans(info, frames(info), plans, log, If(info Is primary, 10, 14 + info.ViewIndex))
        Next

        For Each info In infos
            If info Is Nothing OrElse Not frames.ContainsKey(info) Then Continue For
            AddHolePlans(info, frames(info), plans, log)
            AddCutDepthPlans(info, frames(info), plans, log)
            AddRadiusPlans(info, frames(info), plans, norm, log)
        Next

        Return plans
    End Function

    Private Shared Sub AddOverallPlans(info As DrawingViewGeometryInfo, frame As ViewPlacementFrame, plans As List(Of IntentPlan), log As DimensionLogger, priorityBase As Integer)
        If info Is Nothing OrElse info.Extreme Is Nothing OrElse frame Is Nothing Then Return
        Dim ex = info.Extreme

        If ex.LeftVertical IsNot Nothing AndAlso ex.RightVertical IsNot Nothing Then
            Dim sourceLine As DvLineSheetInfo = LongestLine(ex.BottomHorizontal, ex.TopHorizontal)
            If sourceLine Is Nothing Then GoTo SkipHorizontalTotal
            Dim expected As Double = sourceLine.Length
            If expected <= MinLinearDistanceM Then GoTo SkipHorizontalTotal
            plans.Add(New IntentPlan With {
                .Kind = IntentPlanKind.OverallHorizontal,
                .ViewInfo = info,
                .Frame = frame,
                .Source1 = sourceLine.Line,
                .P1 = New Point2D With {.X = sourceLine.Sx1, .Y = sourceLine.Sy1},
                .P2 = New Point2D With {.X = sourceLine.Sx2, .Y = sourceLine.Sy2},
                .ExpectedM = expected,
                .Priority = priorityBase,
                .Signature = "TOTAL|V" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & "|H|" & BucketMm(expected),
                .Label = "v3_total_h_v" & info.ViewIndex.ToString(CultureInfo.InvariantCulture),
                .IsHorizontal = True
            })
            log?.LogLine("[DIM][V3][PLAN][TOTAL] axis=H mm=" & (expected * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
        End If
SkipHorizontalTotal:

        If ex.BottomHorizontal IsNot Nothing AndAlso ex.TopHorizontal IsNot Nothing Then
            Dim sourceLine As DvLineSheetInfo = LongestLine(ex.LeftVertical, ex.RightVertical)
            If sourceLine Is Nothing Then GoTo SkipVerticalTotal
            Dim expected As Double = sourceLine.Length
            If expected <= MinLinearDistanceM Then GoTo SkipVerticalTotal
            plans.Add(New IntentPlan With {
                .Kind = IntentPlanKind.OverallVertical,
                .ViewInfo = info,
                .Frame = frame,
                .Source1 = sourceLine.Line,
                .P1 = New Point2D With {.X = sourceLine.Sx1, .Y = sourceLine.Sy1},
                .P2 = New Point2D With {.X = sourceLine.Sx2, .Y = sourceLine.Sy2},
                .ExpectedM = expected,
                .Priority = priorityBase + 1,
                .Signature = "TOTAL|V" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & "|V|" & BucketMm(expected),
                .Label = "v3_total_v_v" & info.ViewIndex.ToString(CultureInfo.InvariantCulture),
                .IsHorizontal = False
            })
            log?.LogLine("[DIM][V3][PLAN][TOTAL] axis=V mm=" & (expected * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
        End If
SkipVerticalTotal:
    End Sub

    Private Shared Function LongestLine(a As DvLineSheetInfo, b As DvLineSheetInfo) As DvLineSheetInfo
        If a Is Nothing Then Return b
        If b Is Nothing Then Return a
        If a.Length >= b.Length Then Return a
        Return b
    End Function

    Private Shared Sub AddProminentLinePlans(
        info As DrawingViewGeometryInfo,
        frame As ViewPlacementFrame,
        plans As List(Of IntentPlan),
        usedLinear As HashSet(Of String),
        docCap As Integer,
        log As DimensionLogger)

        If info Is Nothing OrElse info.FullDvLines Is Nothing OrElse usedLinear Is Nothing Then Return
        If usedLinear.Count >= docCap Then Return

        Dim viewMax As Double = Math.Max(info.Box.Width, info.Box.Height)
        Dim minLen As Double = Math.Max(MinUsefulLineMm / 1000.0R, viewMax * 0.08R)
        Dim axisTol As Double = Math.Max(viewMax * 0.0025R, 0.00012R)

        Dim candidates =
            info.FullDvLines.
                Where(Function(l) l IsNot Nothing AndAlso l.Line IsNot Nothing AndAlso l.Length >= minLen).
                Where(Function(l) Not IsExtremeLine(info, l)).
                Select(Function(l) New With {.Line = l, .Score = ScoreLineIntent(info, l, axisTol)}).
                Where(Function(x) x.Score < 90).
                OrderBy(Function(x) x.Score).
                ThenByDescending(Function(x) x.Line.Length).
                ToList()

        Dim perView As Integer = 0
        For Each c In candidates
            If usedLinear.Count >= docCap OrElse perView >= 3 Then Exit For
            Dim mmBucket As String = BucketMm(c.Line.Length)
            Dim sig As String = "LINE|" & mmBucket
            If usedLinear.Contains(sig) Then Continue For
            usedLinear.Add(sig)
            perView += 1

            plans.Add(New IntentPlan With {
                .Kind = IntentPlanKind.LineLength,
                .ViewInfo = info,
                .Frame = frame,
                .Source1 = c.Line.Line,
                .ExpectedM = c.Line.Length,
                .Priority = 30 + perView,
                .Signature = sig,
                .Label = "v3_line_" & mmBucket,
                .IsHorizontal = Math.Abs(c.Line.Sy2 - c.Line.Sy1) <= axisTol
            })
            log?.LogLine("[DIM][V3][PLAN][LINE] view=" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) &
                         " mm=" & (c.Line.Length * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
        Next
    End Sub

    Private Shared Function ScoreLineIntent(info As DrawingViewGeometryInfo, l As DvLineSheetInfo, axisTol As Double) As Integer
        Dim dx As Double = Math.Abs(l.Sx2 - l.Sx1)
        Dim dy As Double = Math.Abs(l.Sy2 - l.Sy1)
        Dim axisAligned As Boolean = (dx <= axisTol AndAlso dy > axisTol) OrElse (dy <= axisTol AndAlso dx > axisTol)
        If Not axisAligned Then Return 99
        Dim mm As Integer = CInt(Math.Round(l.Length * 1000.0R))
        If mm < CInt(MinUsefulLineMm) Then Return 99
        If mm >= 300 Then Return 12
        If mm >= 80 Then Return 16
        If mm >= 20 Then Return 22
        If mm >= 10 Then Return 35
        Return 80
    End Function

    Private Shared Sub AddCutDepthPlans(info As DrawingViewGeometryInfo, frame As ViewPlacementFrame, plans As List(Of IntentPlan), log As DimensionLogger)
        If info Is Nothing OrElse info.FullDvLines Is Nothing OrElse info.Extreme Is Nothing Then Return
        If info.Extreme.TopHorizontal Is Nothing AndAlso info.Extreme.BottomHorizontal Is Nothing Then Return

        Dim viewMax As Double = Math.Max(info.Box.Width, info.Box.Height)
        Dim axisTol As Double = Math.Max(viewMax * 0.0025R, 0.00012R)
        Dim minDepth As Double = 0.0015R
        Dim maxDepth As Double = Math.Max(info.Box.Height * 0.72R, 0.006R)

        Dim candidates =
            info.FullDvLines.
                Where(Function(l) l IsNot Nothing AndAlso l.Line IsNot Nothing).
                Where(Function(l) Math.Abs(l.Sx2 - l.Sx1) <= axisTol AndAlso l.Length >= minDepth AndAlso l.Length <= maxDepth).
                Where(Function(l) Not IsExtremeLine(info, l)).
                OrderBy(Function(l) Math.Abs((l.Length * 1000.0R) - 20.0R)).
                ThenByDescending(Function(l) l.Length).
                ToList()

        If candidates.Count = 0 Then Return

        Dim c = candidates.First()
        plans.Add(New IntentPlan With {
            .Kind = IntentPlanKind.CutDepthVertical,
            .ViewInfo = info,
            .Frame = frame,
            .Source1 = c.Line,
            .P1 = New Point2D With {.X = c.Sx1, .Y = c.Sy1},
            .P2 = New Point2D With {.X = c.Sx2, .Y = c.Sy2},
            .ExpectedM = c.Length,
            .Priority = 18 + info.ViewIndex,
            .Signature = "CUT_DEPTH|V" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & "|" & BucketMm(c.Length),
            .Label = "v3_cut_depth_" & BucketMm(c.Length),
            .IsHorizontal = False
        })
        log?.LogLine("[DIM][V3][PLAN][CUT_DEPTH] view=" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) &
                     " mm=" & (c.Length * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
    End Sub

    Private Shared Sub AddHolePlans(info As DrawingViewGeometryInfo, frame As ViewPlacementFrame, plans As List(Of IntentPlan), log As DimensionLogger)
        Dim holes As List(Of HoleInfo) = CollectInteriorHoles(info, log)
        If holes.Count = 0 Then Return

        For Each g In holes.GroupBy(Function(h) h.DiameterMm).OrderByDescending(Function(gp) gp.Key)
            Dim h As HoleInfo = g.OrderBy(Function(x) x.CySheet).ThenBy(Function(x) x.CxSheet).First()
            Dim prefix As String = If(g.Count() > 1, g.Count().ToString(CultureInfo.InvariantCulture) & "x ", "")
            plans.Add(New IntentPlan With {
                .Kind = IntentPlanKind.HoleDiameter,
                .ViewInfo = info,
                .Frame = frame,
                .Source1 = h.Circle,
                .ExpectedM = h.RadiusM * 2.0R,
                .Priority = 20,
                .Signature = "HOLE_DIA|V" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & "|" & h.DiameterMm.ToString(CultureInfo.InvariantCulture),
                .Label = "v3_hole_dia_" & h.DiameterMm.ToString(CultureInfo.InvariantCulture),
                .Prefix = prefix
            })
            log?.LogLine("[DIM][V3][PLAN][HOLE_DIA] view=" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) &
                         " dia_mm=" & h.DiameterMm.ToString(CultureInfo.InvariantCulture) &
                         " count=" & g.Count().ToString(CultureInfo.InvariantCulture))
        Next
        log?.LogLine("[DIM][V3][HOLE][DIST][SKIP] Sin geometria auxiliar ni AddDistance: solo diametros/radios sobre entidades reales.")
    End Sub

    Private Shared Sub AddRadiusPlans(info As DrawingViewGeometryInfo, frame As ViewPlacementFrame, plans As List(Of IntentPlan), norm As DimensioningNormConfig, log As DimensionLogger)
        Dim col As Object = Nothing
        Try : col = CallByName(info.View, "DVArcs2d", CallType.Get) : Catch : col = Nothing : End Try
        Dim n As Integer = SafeCount(col)
        If n <= 0 Then Return
        Dim minR As Double = Math.Max(MinHoleRadiusMm, Math.Min(norm.MinRadiusToDimensionMm, 8.0R))
        Dim used As New HashSet(Of Integer)()
        For i As Integer = 1 To n
            If used.Count >= 2 Then Exit For
            Dim arc As Object = Nothing
            Try : arc = CallByName(col, "Item", CallType.Method, i) : Catch : arc = Nothing : End Try
            If arc Is Nothing Then Continue For
            Dim r As Double = 0R
            If Not TryRadiusM(arc, r) Then Continue For
            Dim rMm As Integer = CInt(Math.Round(r * 1000.0R))
            If rMm < minR OrElse used.Contains(rMm) Then Continue For
            used.Add(rMm)
            plans.Add(New IntentPlan With {
                .Kind = IntentPlanKind.Radius,
                .ViewInfo = info,
                .Frame = frame,
                .Source1 = arc,
                .ExpectedM = r,
                .Priority = 55 + used.Count,
                .Signature = "R|V" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & "|" & rMm.ToString(CultureInfo.InvariantCulture),
                .Label = "v3_radius_" & rMm.ToString(CultureInfo.InvariantCulture)
            })
            log?.LogLine("[DIM][V3][PLAN][RADIUS] view=" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) & " r_mm=" & rMm.ToString(CultureInfo.InvariantCulture))
        Next
    End Sub

    Private Shared Function TryCreatePlan(
        draft As DraftDocument,
        sheet As Sheet,
        dims As Dimensions,
        styleObj As Object,
        p As IntentPlan,
        log As DimensionLogger,
        ByRef createdOut As FrameworkDimension) As Boolean

        createdOut = Nothing
        If p Is Nothing OrElse dims Is Nothing Then Return False
        log?.LogLine("[DIM][V3][CREATE][TRY] label=" & p.Label & " kind=" & p.Kind.ToString())

        Try
            Select Case p.Kind
                Case IntentPlanKind.OverallHorizontal, IntentPlanKind.OverallVertical, IntentPlanKind.LineLength, IntentPlanKind.CutDepthVertical
                    createdOut = TryCreateLengthOnExistingReference(dims, p, log)
                    If createdOut Is Nothing Then Return False

                Case IntentPlanKind.HoleDiameter
                    createdOut = DrawingViewDimensionCreator.TryCreateCircularDiameterOnReference(dims, p.Source1, log)
                    If createdOut Is Nothing Then Return False
                    TryApplyPrefix(createdOut, p.Prefix, log)

                Case IntentPlanKind.Radius
                    createdOut = DrawingViewDimensionCreator.TryCreateRadiusOnReference(dims, p.Source1, log)
                    If createdOut Is Nothing Then Return False

                Case IntentPlanKind.HoleToLeft, IntentPlanKind.HoleToBottom, IntentPlanKind.HoleSpacingHorizontal, IntentPlanKind.HoleSpacingVertical
                    log?.LogLine("[DIM][V3][CREATE][SKIP] label=" & p.Label & " reason=no_aux_geometry_no_adddistance")
                    Return False
            End Select

            DrawingViewDimensionCreator.TryApplyStyleToDimension(createdOut, styleObj, log)
            ForceHorizontalVerticalAxis(createdOut, p, log)
            ApplyTextPolicy(createdOut, p)
            TrySetTrackDistance(createdOut, p)
            log?.LogLine("[DIM][V3][CREATE][OK] label=" & p.Label)
            Return True
        Catch ex As Exception
            log?.LogLine("[DIM][V3][CREATE][FAIL] label=" & p.Label & " msg=" & ex.Message)
            Return False
        End Try
    End Function

    Private Shared Function TryCreateLengthOnExistingReference(dims As Dimensions, p As IntentPlan, log As DimensionLogger) As FrameworkDimension
        If dims Is Nothing OrElse p Is Nothing OrElse p.Source1 Is Nothing Then Return Nothing
        Dim d As FrameworkDimension = Nothing
        Try
            Dim refObj As Object = p.Source1
            Try
                refObj = CallByName(p.Source1, "Reference", CallType.Get)
            Catch
            End Try
            d = TryCast(CallByName(dims, "AddLength", CallType.Method, refObj), FrameworkDimension)
        Catch ex As Exception
            log?.LogLine("[DIM][V3][ADDLENGTH][FAIL] label=" & p.Label & " msg=" & ex.Message)
            d = Nothing
        End Try

        If d Is Nothing Then Return Nothing

        ForceHorizontalVerticalAxis(d, p, log)

        Dim v As Double = ReadDimensionValueMeters(d)
        If Not Double.IsNaN(v) AndAlso p.ExpectedM > 0R AndAlso Math.Abs(v - p.ExpectedM) > 0.002R Then
            Try
                d.Delete()
            Catch
            End Try
            log?.LogLine("[DIM][V3][ADDLENGTH][DROP] label=" & p.Label & " reason=value_mismatch expected_mm=" &
                         (p.ExpectedM * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture) &
                         " actual_mm=" & (v * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
            Return Nothing
        End If

        log?.LogLine("[DIM][V3][ADDLENGTH][OK] label=" & p.Label &
                     " axis=" & If(p.IsHorizontal, "H", "V") &
                     " mm=" & (p.ExpectedM * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
        Return d
    End Function

    Private Shared Sub TryApplyAxisRelation(sheet As Sheet, lineObj As Object, horizontal As Boolean, log As DimensionLogger, label As String)
        If sheet Is Nothing OrElse lineObj Is Nothing Then Return
        Try
            Dim rels As Object = CallByName(sheet, "Relations2d", CallType.Get)
            If rels Is Nothing Then Return
            If horizontal Then
                CallByName(rels, "AddHorizontal", CallType.Method, lineObj, True)
            Else
                CallByName(rels, "AddVertical", CallType.Method, lineObj, True)
            End If
            log?.LogLine("[DIM][V3][REL2D][OK] label=" & label & " relation=" & If(horizontal, "AddHorizontal", "AddVertical"))
        Catch ex As Exception
            log?.LogLine("[DIM][V3][REL2D][WARN] label=" & label & " msg=" & ex.Message)
        End Try
    End Sub

    Private Shared Sub ApplyAxisRelationsToCreatedDimensions(sheet As Sheet, createdDims As IList(Of CreatedIntentDimension), log As DimensionLogger)
        If sheet Is Nothing OrElse createdDims Is Nothing Then Return
        For Each item In createdDims
            If item Is Nothing OrElse item.Plan Is Nothing Then Continue For
            Dim p As IntentPlan = item.Plan
            If Not IsLengthBasedPlan(p) Then Continue For
            TryApplyAxisRelation(sheet, p.Source1, p.IsHorizontal, log, p.Label)
            ForceHorizontalVerticalAxis(item.Dimension, p, log)
        Next
    End Sub

    Private Shared Function CollectInteriorHoles(info As DrawingViewGeometryInfo, log As DimensionLogger) As List(Of HoleInfo)
        Dim out As New List(Of HoleInfo)()
        If info Is Nothing OrElse info.View Is Nothing Then Return out
        Dim col As Object = Nothing
        Try : col = CallByName(info.View, "DVCircles2d", CallType.Get) : Catch : col = Nothing : End Try
        Dim n As Integer = SafeCount(col)
        If n <= 0 Then Return out

        Dim maxR As Double = Math.Max(Math.Min(info.Box.Width, info.Box.Height) * 0.55R, MinHoleRadiusMm / 1000.0R)
        For i As Integer = 1 To n
            Dim c As Object = Nothing
            Try : c = CallByName(col, "Item", CallType.Method, i) : Catch : c = Nothing : End Try
            If c Is Nothing Then Continue For
            Dim cxV As Double = 0R, cyV As Double = 0R, r As Double = 0R
            If Not TryCircleCenterRadiusView(c, cxV, cyV, r) Then Continue For
            If r * 1000.0R < MinHoleRadiusMm Then Continue For
            If r > maxR Then Continue For
            Dim sx As Double = 0R, sy As Double = 0R
            Try : info.View.ViewToSheet(cxV, cyV, sx, sy) : Catch : Continue For : End Try
            out.Add(New HoleInfo With {.Circle = c, .CxSheet = sx, .CySheet = sy, .RadiusM = r, .DiameterMm = CInt(Math.Round(r * 2000.0R))})
        Next

        If out.Count > 0 Then
            log?.LogLine("[DIM][V3][HOLE][COLLECT] view=" & info.ViewIndex.ToString(CultureInfo.InvariantCulture) &
                         " holes=" & out.Count.ToString(CultureInfo.InvariantCulture))
        End If
        Return out
    End Function

    Private Shared Function IsExtremeLine(info As DrawingViewGeometryInfo, l As DvLineSheetInfo) As Boolean
        If info Is Nothing OrElse info.Extreme Is Nothing OrElse l Is Nothing Then Return False
        Return SameLine(info.Extreme.LeftVertical, l) OrElse SameLine(info.Extreme.RightVertical, l) OrElse
               SameLine(info.Extreme.BottomHorizontal, l) OrElse SameLine(info.Extreme.TopHorizontal, l)
    End Function

    Private Shared Function SameLine(a As DvLineSheetInfo, b As DvLineSheetInfo) As Boolean
        Return a IsNot Nothing AndAlso b IsNot Nothing AndAlso Object.ReferenceEquals(a.Line, b.Line)
    End Function

    Private Shared Function IsFlatView(name As String) As Boolean
        If String.IsNullOrWhiteSpace(name) Then Return False
        Return name.IndexOf("flat", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               name.IndexOf("desple", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               name.IndexOf("desarrollo", StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    Private Shared Function TryCircleCenterRadiusView(c As Object, ByRef cx As Double, ByRef cy As Double, ByRef r As Double) As Boolean
        cx = 0R : cy = 0R : r = 0R
        If c Is Nothing Then Return False
        Try
            If TypeOf c Is DVCircle2d Then
                Dim cc As DVCircle2d = CType(c, DVCircle2d)
                cc.GetCenterPoint(cx, cy)
                Try : r = CDbl(CallByName(cc, "Radius", CallType.Get)) : Catch : r = CDbl(CallByName(cc, "Diameter", CallType.Get)) / 2.0R : End Try
                Return r > 0R
            End If
            CallByName(c, "GetCenterPoint", CallType.Method, cx, cy)
            r = Convert.ToDouble(CallByName(c, "Radius", CallType.Get), CultureInfo.InvariantCulture)
            Return r > 0R
        Catch
            Return False
        End Try
    End Function

    Private Shared Function TryRadiusM(o As Object, ByRef r As Double) As Boolean
        r = 0R
        If o Is Nothing Then Return False
        Try
            r = Convert.ToDouble(CallByName(o, "Radius", CallType.Get), CultureInfo.InvariantCulture)
            Return r > 1.0E-9R AndAlso Not Double.IsNaN(r)
        Catch
            Return False
        End Try
    End Function

    Private Shared Sub TryApplyPrefix(d As FrameworkDimension, prefix As String, log As DimensionLogger)
        If d Is Nothing OrElse String.IsNullOrWhiteSpace(prefix) Then Return
        For Each prop In New String() {"Prefix", "PrefixText", "TextPrefix", "PreText"}
            Try
                CallByName(d, prop, CallType.Let, prefix)
                log?.LogLine("[DIM][V3][TEXT][PREFIX] prop=" & prop & " value=" & prefix.Trim())
                Return
            Catch
            End Try
        Next
    End Sub

    Private Shared Sub ForceHorizontalVerticalAxis(d As FrameworkDimension, p As IntentPlan, log As DimensionLogger)
        If d Is Nothing Then Return
        If p IsNot Nothing AndAlso Not IsLengthBasedPlan(p) Then Return
        Try
            CallByName(d, "MeasurementAxisEx", CallType.Let, SolidEdgeConstants.DimAxisModeConstants.igDimAxisModeDefault)
            log?.LogLine("[DIM][V3][AXIS_MODE] label=" & If(p Is Nothing, "", p.Label) & " MeasurementAxisEx=igDimAxisModeDefault")
        Catch ex As Exception
            Try
                CallByName(d, "MeasurementAxisEx", CallType.Let, 1)
                log?.LogLine("[DIM][V3][AXIS_MODE] label=" & If(p Is Nothing, "", p.Label) & " MeasurementAxisEx=1")
            Catch ex2 As Exception
                log?.LogLine("[DIM][V3][AXIS_MODE][WARN] label=" & If(p Is Nothing, "", p.Label) & " msg=" & ex.Message)
            End Try
        End Try

        If p IsNot Nothing Then
            Try
                CallByName(d, "MeasurementAxisDirection", CallType.Let, False)
            Catch
            End Try
            Try
                CallByName(d, "ProjectionLineDirection", CallType.Let, p.IsHorizontal)
            Catch
            End Try
        End If
    End Sub

    Private Shared Sub ApplyTextPolicy(d As FrameworkDimension, p As IntentPlan)
        If d Is Nothing Then Return
        Dim isVertical As Boolean = p IsNot Nothing AndAlso Not p.IsHorizontal AndAlso
            (p.Kind = IntentPlanKind.OverallVertical OrElse p.Kind = IntentPlanKind.HoleToBottom OrElse p.Kind = IntentPlanKind.HoleSpacingVertical)
        Try : CallByName(d, "CoordinateTextPosition", CallType.Let, 1) : Catch : End Try
        Try : CallByName(d, "TextPosition", CallType.Let, 1) : Catch : End Try
        Try : CallByName(d, "TextOrientation", CallType.Let, If(isVertical, 2, 1)) : Catch : End Try
        Try : CallByName(d, "SetTextOffsets", CallType.Method, 0.0R, 0.0035R) : Catch : End Try
    End Sub

    Private Shared Sub TrySetTrackDistance(d As FrameworkDimension, p As IntentPlan)
        If d Is Nothing OrElse p Is Nothing Then Return
        Dim td As Double = 0.005R
        Select Case p.Kind
            Case IntentPlanKind.OverallHorizontal, IntentPlanKind.OverallVertical
                td = 0.007R
            Case IntentPlanKind.HoleDiameter, IntentPlanKind.Radius
                td = 0.004R
            Case IntentPlanKind.HoleToLeft, IntentPlanKind.HoleToBottom, IntentPlanKind.HoleSpacingHorizontal, IntentPlanKind.HoleSpacingVertical
                td = 0.005R
            Case Else
                td = 0.005R
        End Select
        Try : CallByName(d, "TrackDistance", CallType.Let, td) : Catch : End Try
    End Sub

    Private Shared Function BuildProtectedZoneBoxes(
        sheetArea As BoundingBox2D,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D)) As List(Of BoundingBox2D)

        Dim boxes As New List(Of BoundingBox2D)()
        If protectedZones IsNot Nothing Then
            For Each z In protectedZones
                If z IsNot Nothing Then boxes.Add(z.ToBoundingBox2D())
            Next
        End If

        If sheetArea IsNot Nothing AndAlso norm IsNot Nothing AndAlso norm.AvoidTitleBlock Then
            Dim tb As BoundingBox2D = DimensionPlacementService.GetTitleBlockAvoidanceBox(sheetArea, norm)
            If tb IsNot Nothing Then boxes.Add(tb)
        End If

        If sheetArea IsNot Nothing AndAlso norm IsNot Nothing AndAlso norm.AvoidBorder Then
            Dim h As Double = sheetArea.Height
            If h > 1.0E-6R Then
                boxes.Add(New BoundingBox2D With {
                    .MinX = sheetArea.MinX,
                    .MinY = sheetArea.MaxY - h * 0.12R,
                    .MaxX = sheetArea.MaxX,
                    .MaxY = sheetArea.MaxY
                })
            End If
        End If

        Return boxes
    End Function

    Private Shared Sub CompactPlaceDimension(
        d As FrameworkDimension,
        p As IntentPlan,
        sheet As Sheet,
        infos As IList(Of DrawingViewGeometryInfo),
        placed As IList(Of CreatedIntentDimension),
        zones As IList(Of BoundingBox2D),
        sheetArea As BoundingBox2D,
        log As DimensionLogger)

        If d Is Nothing OrElse p Is Nothing OrElse p.Frame Is Nothing Then Return
        If Not IsLinearPlacementPlan(p) Then Return

        Dim originalTd As Double = SafeTrackDistance(d, 0.005R)
        Dim candidates As List(Of PlacementCandidate) = BuildPlacementCandidates(p, sheetArea)
        If candidates.Count = 0 Then Return

        Dim best As PlacementCandidate = Nothing
        Dim bestPenalty As Integer = Integer.MaxValue

        For Each c In candidates
            TrySetTrackDistanceRaw(d, originalTd)
            If AlignDimensionLineToTarget(d, p.IsHorizontal, c.Target, log) Then
                Dim penalty As Integer = ScorePlacedDimension(d, p, infos, placed, zones, sheetArea)
                If penalty < bestPenalty Then
                    bestPenalty = penalty
                    best = c
                End If
                If penalty = 0 Then
                    log?.LogLine("[DIM][V3][PLACE] label=" & p.Label & " side=" & c.Side.ToString() &
                                 " target=" & c.Target.ToString("0.######", CultureInfo.InvariantCulture) &
                                 " compact=True")
                    Return
                End If
            End If
        Next

        If best IsNot Nothing Then
            TrySetTrackDistanceRaw(d, originalTd)
            AlignDimensionLineToTarget(d, p.IsHorizontal, best.Target, log)
            log?.LogLine("[DIM][V3][PLACE][BEST_EFFORT] label=" & p.Label & " side=" & best.Side.ToString() &
                         " penalty=" & bestPenalty.ToString(CultureInfo.InvariantCulture))
        End If
    End Sub

    Private Shared Function IsLinearPlacementPlan(p As IntentPlan) As Boolean
        If p Is Nothing Then Return False
        Select Case p.Kind
            Case IntentPlanKind.OverallHorizontal,
                 IntentPlanKind.OverallVertical,
                 IntentPlanKind.HoleToLeft,
                 IntentPlanKind.HoleToBottom,
                 IntentPlanKind.HoleSpacingHorizontal,
                 IntentPlanKind.HoleSpacingVertical,
                 IntentPlanKind.CutDepthVertical
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function IsLengthBasedPlan(p As IntentPlan) As Boolean
        If p Is Nothing Then Return False
        Select Case p.Kind
            Case IntentPlanKind.OverallHorizontal,
                 IntentPlanKind.OverallVertical,
                 IntentPlanKind.LineLength,
                 IntentPlanKind.CutDepthVertical
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function BuildPlacementCandidates(p As IntentPlan, sheetArea As BoundingBox2D) As List(Of PlacementCandidate)
        Dim out As New List(Of PlacementCandidate)()
        If p Is Nothing OrElse p.Frame Is Nothing Then Return out

        Dim rowGap As Double = 0.0035R
        Dim firstGap As Double = 0.004R
        Dim minSheet As Double = If(sheetArea Is Nothing, 0.0R, If(p.IsHorizontal, sheetArea.MinY, sheetArea.MinX))
        Dim maxSheet As Double = If(sheetArea Is Nothing, Double.MaxValue, If(p.IsHorizontal, sheetArea.MaxY, sheetArea.MaxX))

        If p.IsHorizontal Then
            Dim preferTop As Boolean = (p.Kind = IntentPlanKind.OverallHorizontal OrElse p.Kind = IntentPlanKind.HoleSpacingHorizontal)
            For lane As Integer = 0 To 2
                Dim topY As Double = p.Frame.MaxY + firstGap + lane * rowGap
                Dim bottomY As Double = p.Frame.MinY - firstGap - lane * rowGap
                If preferTop Then
                    AddCandidateIfInside(out, topY, DimensionSide.Top, lane, minSheet, maxSheet)
                    AddCandidateIfInside(out, bottomY, DimensionSide.Bottom, lane + 4, minSheet, maxSheet)
                Else
                    AddCandidateIfInside(out, bottomY, DimensionSide.Bottom, lane, minSheet, maxSheet)
                    AddCandidateIfInside(out, topY, DimensionSide.Top, lane + 4, minSheet, maxSheet)
                End If
            Next
        Else
            Dim preferRight As Boolean = (p.Kind = IntentPlanKind.OverallVertical OrElse p.Kind = IntentPlanKind.HoleSpacingVertical)
            For lane As Integer = 0 To 2
                Dim rightX As Double = p.Frame.MaxX + firstGap + lane * rowGap
                Dim leftX As Double = p.Frame.MinX - firstGap - lane * rowGap
                If preferRight Then
                    AddCandidateIfInside(out, rightX, DimensionSide.Right, lane, minSheet, maxSheet)
                    AddCandidateIfInside(out, leftX, DimensionSide.Left, lane + 4, minSheet, maxSheet)
                Else
                    AddCandidateIfInside(out, leftX, DimensionSide.Left, lane, minSheet, maxSheet)
                    AddCandidateIfInside(out, rightX, DimensionSide.Right, lane + 4, minSheet, maxSheet)
                End If
            Next
        End If

        Return out.OrderBy(Function(c) c.Score).ToList()
    End Function

    Private Shared Sub AddCandidateIfInside(list As List(Of PlacementCandidate), target As Double, side As DimensionSide, score As Integer, minSheet As Double, maxSheet As Double)
        If list Is Nothing Then Return
        Dim margin As Double = 0.003R
        If target < minSheet + margin OrElse target > maxSheet - margin Then Return
        list.Add(New PlacementCandidate With {.Target = target, .Side = side, .Score = score})
    End Sub

    Private Shared Function AlignDimensionLineToTarget(d As FrameworkDimension, horizontal As Boolean, target As Double, log As DimensionLogger) As Boolean
        If d Is Nothing Then Return False
        For i As Integer = 0 To 5
            Dim current As Double = If(horizontal, EstimateHorizontalDimensionLineY(d), EstimateVerticalDimensionLineX(d))
            If Double.IsNaN(current) Then current = If(horizontal, TryGetRangeCenterY(d), TryGetRangeCenterX(d))
            If Double.IsNaN(current) Then Return False
            Dim delta As Double = target - current
            If Math.Abs(delta) < 0.00008R Then Return True
            Try
                Dim td As Double = SafeTrackDistance(d, 0.0R)
                CallByName(d, "TrackDistance", CallType.Let, td + delta)
            Catch ex As Exception
                log?.LogLine("[DIM][V3][PLACE][WARN] TrackDistance: " & ex.Message)
                Return False
            End Try
        Next
        Return True
    End Function

    Private Shared Function ScorePlacedDimension(
        d As FrameworkDimension,
        p As IntentPlan,
        infos As IList(Of DrawingViewGeometryInfo),
        placed As IList(Of CreatedIntentDimension),
        zones As IList(Of BoundingBox2D),
        sheetArea As BoundingBox2D) As Integer

        Dim r As BoundingBox2D = Nothing
        If Not TryReadDimensionBox(d, r) Then Return 1000
        Dim penalty As Integer = 0

        If sheetArea IsNot Nothing AndAlso Not BoxInside(r, sheetArea, 0.001R) Then penalty += 500

        If infos IsNot Nothing Then
            For Each info In infos
                If info Is Nothing Then Continue For
                If p IsNot Nothing AndAlso info Is p.ViewInfo Then Continue For
                If BoxesOverlap(r, ToBox2D(info.Box), 0.0008R) Then penalty += 120
            Next
        End If

        If zones IsNot Nothing Then
            For Each z In zones
                If z IsNot Nothing AndAlso BoxesOverlap(r, z, 0.0008R) Then penalty += 180
            Next
        End If

        If placed IsNot Nothing Then
            For Each it In placed
                If it Is Nothing OrElse it.Dimension Is Nothing Then Continue For
                Dim rb As BoundingBox2D = Nothing
                If TryReadDimensionBox(it.Dimension, rb) AndAlso BoxesOverlap(r, rb, 0.0007R) Then penalty += 30
            Next
        End If

        Return penalty
    End Function

    Private Shared Function TryReadDimensionBox(d As FrameworkDimension, ByRef box As BoundingBox2D) As Boolean
        box = Nothing
        If d Is Nothing Then Return False
        Try
            Dim x1 As Double = 0R, y1 As Double = 0R, x2 As Double = 0R, y2 As Double = 0R
            d.Range(x1, y1, x2, y2)
            If Double.IsNaN(x1) OrElse Double.IsNaN(y1) OrElse Double.IsNaN(x2) OrElse Double.IsNaN(y2) Then Return False
            box = New BoundingBox2D With {
                .MinX = Math.Min(x1, x2),
                .MinY = Math.Min(y1, y2),
                .MaxX = Math.Max(x1, x2),
                .MaxY = Math.Max(y1, y2)
            }
            Return True
        Catch
            Return False
        End Try
    End Function

    Private Shared Function ToBox2D(b As ViewSheetBoundingBox) As BoundingBox2D
        Return New BoundingBox2D With {.MinX = b.MinX, .MinY = b.MinY, .MaxX = b.MaxX, .MaxY = b.MaxY}
    End Function

    Private Shared Function BoxInside(inner As BoundingBox2D, outer As BoundingBox2D, margin As Double) As Boolean
        If inner Is Nothing OrElse outer Is Nothing Then Return True
        Return inner.MinX >= outer.MinX + margin AndAlso inner.MinY >= outer.MinY + margin AndAlso
               inner.MaxX <= outer.MaxX - margin AndAlso inner.MaxY <= outer.MaxY - margin
    End Function

    Private Shared Function BoxesOverlap(a As BoundingBox2D, b As BoundingBox2D, margin As Double) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return False
        Return Not (a.MaxX + margin < b.MinX OrElse a.MinX - margin > b.MaxX OrElse
                    a.MaxY + margin < b.MinY OrElse a.MinY - margin > b.MaxY)
    End Function

    Private Shared Function EstimateHorizontalDimensionLineY(d As FrameworkDimension) As Double
        Dim pts As List(Of Tuple(Of Double, Double)) = CollectKeyPointsXY(d)
        If pts Is Nothing OrElse pts.Count < 2 Then Return Double.NaN
        Dim bestDx As Double = -1.0R
        Dim bestY As Double = Double.NaN
        For i As Integer = 0 To pts.Count - 2
            For j As Integer = i + 1 To pts.Count - 1
                Dim dy As Double = Math.Abs(pts(i).Item2 - pts(j).Item2)
                If dy > 0.0004R Then Continue For
                Dim dx As Double = Math.Abs(pts(i).Item1 - pts(j).Item1)
                If dx > bestDx Then
                    bestDx = dx
                    bestY = (pts(i).Item2 + pts(j).Item2) * 0.5R
                End If
            Next
        Next
        If bestDx > 1.0E-9R Then Return bestY
        Return Double.NaN
    End Function

    Private Shared Function EstimateVerticalDimensionLineX(d As FrameworkDimension) As Double
        Dim pts As List(Of Tuple(Of Double, Double)) = CollectKeyPointsXY(d)
        If pts Is Nothing OrElse pts.Count < 2 Then Return Double.NaN
        Dim bestDy As Double = -1.0R
        Dim bestX As Double = Double.NaN
        For i As Integer = 0 To pts.Count - 2
            For j As Integer = i + 1 To pts.Count - 1
                Dim dx As Double = Math.Abs(pts(i).Item1 - pts(j).Item1)
                If dx > 0.0004R Then Continue For
                Dim dy As Double = Math.Abs(pts(i).Item2 - pts(j).Item2)
                If dy > bestDy Then
                    bestDy = dy
                    bestX = (pts(i).Item1 + pts(j).Item1) * 0.5R
                End If
            Next
        Next
        If bestDy > 1.0E-9R Then Return bestX
        Return Double.NaN
    End Function

    Private Shared Function CollectKeyPointsXY(d As FrameworkDimension) As List(Of Tuple(Of Double, Double))
        Dim list As New List(Of Tuple(Of Double, Double))()
        Try
            Dim n As Integer = CInt(CallByName(d, "KeyPointCount", CallType.Get))
            For i As Integer = 0 To n - 1
                Dim px As Double = 0R, py As Double = 0R, pz As Double = 0R
                Dim kpt As SolidEdgeConstants.KeyPointType
                Dim hdl As SolidEdgeConstants.HandleType
                d.GetKeyPoint(i, px, py, pz, kpt, hdl)
                list.Add(New Tuple(Of Double, Double)(px, py))
            Next
        Catch
            Return Nothing
        End Try
        Return list
    End Function

    Private Shared Function TryGetRangeCenterX(d As FrameworkDimension) As Double
        Try
            Dim b As BoundingBox2D = Nothing
            If TryReadDimensionBox(d, b) Then Return (b.MinX + b.MaxX) * 0.5R
        Catch
        End Try
        Return Double.NaN
    End Function

    Private Shared Function TryGetRangeCenterY(d As FrameworkDimension) As Double
        Try
            Dim b As BoundingBox2D = Nothing
            If TryReadDimensionBox(d, b) Then Return (b.MinY + b.MaxY) * 0.5R
        Catch
        End Try
        Return Double.NaN
    End Function

    Private Shared Function SafeTrackDistance(d As FrameworkDimension, fallback As Double) As Double
        Try
            Return Convert.ToDouble(CallByName(d, "TrackDistance", CallType.Get), CultureInfo.InvariantCulture)
        Catch
            Return fallback
        End Try
    End Function

    Private Shared Sub TrySetTrackDistanceRaw(d As FrameworkDimension, value As Double)
        If d Is Nothing Then Return
        Try : CallByName(d, "TrackDistance", CallType.Let, value) : Catch : End Try
    End Sub

    Private Shared Function ReadDimensionValueMeters(d As FrameworkDimension) As Double
        If d Is Nothing Then Return Double.NaN
        Try : Return CDbl(d.Value) : Catch : End Try
        Try : Return CDbl(CallByName(d, "DisplayValue", CallType.Get)) : Catch : Return Double.NaN : End Try
    End Function

    Private Shared Function BucketMm(vM As Double) As String
        Return CInt(Math.Round((vM * 1000.0R) / DuplicateValueTolMm)).ToString(CultureInfo.InvariantCulture)
    End Function

    Private Shared Function SafeCount(col As Object) As Integer
        If col Is Nothing Then Return 0
        Try : Return CInt(CallByName(col, "Count", CallType.Get)) : Catch : Return 0 : End Try
    End Function
End Class
