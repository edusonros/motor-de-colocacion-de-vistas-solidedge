Option Strict Off

Imports Extraer_dft_dxf_flatdxf.DimensioningLab

Namespace DimensioningCore
    Public Enum DimPatternMode
        PreviewPatternPlan = 0
        PreviewSymmetryPattern = 0
        TestCreatePatternCurrentView = 1
        TestPatternCurrentView = 1
        ApplyPatternCurrentView = 2
        ProbeCreateOneDistance = 3
        ProbeCenterAnchorCreation = 4
    End Enum

    Public Enum HolePatternType
        NoHoles = 0
        SingleHole = 1
        SingleRow = 2
        SingleColumn = 3
        RectangularGrid = 4
        SymmetricTwoRows = 5
        SymmetricMultiRows = 6
        MultipleDiameterGrid = 7
        IrregularPattern = 8
        MixedPattern = 9
    End Enum

    Public Enum HolePatternSymmetryMode
        None = 0
        Horizontal = 1
        Vertical = 2
        Both = 3
    End Enum

    Public Enum PatternReferencePolicy
        UseOuterMostContour = 0
        UseTotalDimensionReference = 1
        UseNearestFunctionalEdge = 2
        UseBendLineIfDetected = 3
        ManualOverride = 4
    End Enum

    Public Class DimPatternResult
        Public Property Symmetric As Boolean
        Public Property ChainOk As Integer
        Public Property NoteOk As Boolean
        Public Property AxisOk As Boolean
        Public Property YOk As Boolean
        Public Property FailedCount As Integer
        Public Property Success As Boolean
        Public Property Reason As String = ""
        Public Property Pattern As DimHolePatternInfo
        Public Property Plan As HolePatternDimensionPlan
        Public Property PlanArtifactPath As String = ""
        Public Property CreateArtifactPath As String = ""
    End Class

    Public Class HolePatternDimensionPlan
        Public Property ViewName As String = ""
        Public Property HoleCount As Integer
        Public Property PatternType As HolePatternType = HolePatternType.NoHoles
        Public Property DiameterGroups As New List(Of HoleDiameterGroup)()
        Public Property Rows As New List(Of HoleRow)()
        Public Property Columns As New List(Of HoleColumn)()
        Public Property Holes As New List(Of HoleInfo)()
        Public Property Symmetry As New HolePatternSymmetryInfo()
        Public Property References As New PatternReferenceSet()
        Public Property PlannedDimensions As New List(Of PlannedDimension)()
        Public Property PlannedDiameterDimensions As New List(Of PlannedDiameterDimension)()
        Public Property PlannedAnnotations As New List(Of PlannedAnnotation)()
        Public Property PlannedCenterlines As New List(Of PlannedCenterline)()
        Public Property PlacementLevels As New PatternPlacementLevels()
        Public Property Warnings As New List(Of String)()
        Public Property FallbackMode As String = ""
        Public Property ReferencePolicy As PatternReferencePolicy = PatternReferencePolicy.UseOuterMostContour
        Public Property PlanArtifactPath As String = ""
        Public Property AllPlannedGeometrySafe As Boolean
        Public ReadOnly Property ChainDimensionCount As Integer
            Get
                Return PlannedDimensions.Where(Function(d) d IsNot Nothing AndAlso String.Equals(d.DimType, "ChainX", StringComparison.OrdinalIgnoreCase)).Count()
            End Get
        End Property
        Public ReadOnly Property YDimensionCount As Integer
            Get
                Return PlannedDimensions.Where(Function(d) d IsNot Nothing AndAlso String.Equals(d.DimType, "YPosition", StringComparison.OrdinalIgnoreCase)).Count()
            End Get
        End Property
    End Class

    Public Class HoleInfo
        Public Property CircleIndex As Integer
        Public Property RawCenterX As Double
        Public Property RawCenterY As Double
        Public Property SheetCenterX As Double
        Public Property SheetCenterY As Double
        Public Property RawDiameter As Double
        Public Property DiameterGroupId As Integer
        Public Property RowId As Integer
        Public Property ColumnId As Integer
        Public Property SourceCircle As DVGeom2CircleInfo
    End Class

    Public Class HoleDiameterGroup
        Public Property GroupId As Integer
        Public Property RawDiameter As Double
        Public Property Holes As New List(Of HoleInfo)()
    End Class

    Public Class HoleRow
        Public Property RowId As Integer
        Public Property RawY As Double
        Public Property HolesSortedByX As New List(Of HoleInfo)()
    End Class

    Public Class HoleColumn
        Public Property ColumnId As Integer
        Public Property RawX As Double
        Public Property HolesSortedByY As New List(Of HoleInfo)()
    End Class

    Public Class HolePatternSymmetryInfo
        Public Property HorizontalOk As Boolean
        Public Property VerticalOk As Boolean
        Public Property AxisY As Double
        Public Property AxisX As Double
        Public Property Mode As HolePatternSymmetryMode = HolePatternSymmetryMode.None
        Public Property Reason As String = ""
    End Class

    Public Class PatternReferenceSet
        Public Property Policy As PatternReferencePolicy = PatternReferencePolicy.UseOuterMostContour
        Public Property ExistingTotalLeftRef As PatternReferenceCandidate
        Public Property ExistingTotalRightRef As PatternReferenceCandidate
        Public Property ExistingTotalTopRef As PatternReferenceCandidate
        Public Property ExistingTotalBottomRef As PatternReferenceCandidate
        Public Property TotalLeftRef As PatternReferenceCandidate
        Public Property TotalRightRef As PatternReferenceCandidate
        Public Property TotalTopRef As PatternReferenceCandidate
        Public Property TotalBottomRef As PatternReferenceCandidate
        Public Property FoldOuterLeftRef As PatternReferenceCandidate
        Public Property FoldBodyLeftRef As PatternReferenceCandidate
        Public Property BodyTopRef As PatternReferenceCandidate
        Public Property BodyBottomRef As PatternReferenceCandidate
        Public Property FoldTopRef As PatternReferenceCandidate
        Public Property FoldBottomRef As PatternReferenceCandidate
        Public Property PatternLeftRef As PatternReferenceCandidate
        Public Property PatternRightRef As PatternReferenceCandidate
        Public Property PatternTopRef As PatternReferenceCandidate
        Public Property PatternBottomRef As PatternReferenceCandidate
        Public Property BendOrFoldRefs As New List(Of PatternReferenceCandidate)()
        Public Property InnerFeatureRefs As New List(Of PatternReferenceCandidate)()
        Public Property VerticalCandidates As New List(Of PatternReferenceCandidate)()
        Public Property HorizontalCandidates As New List(Of PatternReferenceCandidate)()
    End Class

    Public Class PatternReferenceCandidate
        Public Property RoleCandidate As String = ""
        Public Property Line As DVGeom2LineInfo
        Public Property LineIndex As Integer
        Public Property Orientation As String = ""
        Public Property RawCoordinate As Double
        Public Property SheetCoordinate As Double
        Public Property RawLength As Double
    End Class

    Public Class PatternPlacementLevels
        Public Property AxisLevel As Integer = 1
        Public Property PatternDimensionLevel As Integer = 2
        Public Property TotalDimensionLevel As Integer = 3
        Public Property ChainOffsetFromTopRefSheet As Double = 0.014R
        Public Property TotalDimOffsetFromChainSheet As Double = 0.012R
        Public Property YDimLeftOffsetSheet As Double = 0.016R
        Public Property NoteOffsetXSheet As Double = -0.01R
        Public Property NoteOffsetYSheet As Double = 0.018R
        Public Property CenterlineExtensionRaw As Double = 0.02R
    End Class

    Public Class PlannedDimension
        Public Property Name As String = ""
        Public Property DimType As String = ""
        Public Property Orientation As String = ""
        Public Property FromRole As String = ""
        Public Property ToRole As String = ""
        Public Property FromRawX As Double
        Public Property FromRawY As Double
        Public Property ToRawX As Double
        Public Property ToRawY As Double
        Public Property FromSheetX As Double
        Public Property FromSheetY As Double
        Public Property ToSheetX As Double
        Public Property ToSheetY As Double
        Public Property ExpectedValueRaw As Double
        Public Property PlacementSheetX As Double
        Public Property PlacementSheetY As Double
        Public Property Level As Integer
        Public Property SourceHoles As New List(Of HoleInfo)()
        Public Property SourceLines As New List(Of PatternReferenceCandidate)()
        Public Property CreationMethod As String = ""
        Public Property InsideSheet As Boolean
        Public Property NearView As Boolean
        Public Property SafeToDraw As Boolean
        Public Property GuardMessage As String = ""
    End Class

    Public Class PlannedAnnotation
        Public Property Text As String = ""
        Public Property TargetHole As HoleInfo
        Public Property TargetRawX As Double
        Public Property TargetRawY As Double
        Public Property PlacementSheetX As Double
        Public Property PlacementSheetY As Double
        Public Property LeaderTargetSheetX As Double
        Public Property LeaderTargetSheetY As Double
        Public Property InsideSheet As Boolean
        Public Property NearView As Boolean
        Public Property SafeToDraw As Boolean
        Public Property GuardMessage As String = ""
    End Class

    Public Class PlannedDiameterDimension
        Public Property Name As String = ""
        Public Property TargetHole As HoleInfo
        Public Property ExpectedValueRaw As Double
        Public Property PlacementSheetX As Double
        Public Property PlacementSheetY As Double
        Public Property InsideSheet As Boolean
        Public Property NearView As Boolean
        Public Property SafeToDraw As Boolean
        Public Property GuardMessage As String = ""
    End Class

    Public Class PlannedCenterline
        Public Property Name As String = ""
        Public Property RawStartX As Double
        Public Property RawStartY As Double
        Public Property RawEndX As Double
        Public Property RawEndY As Double
        Public Property SheetStartX As Double
        Public Property SheetStartY As Double
        Public Property SheetEndX As Double
        Public Property SheetEndY As Double
        Public Property Style As String = ""
        Public Property InsideSheet As Boolean
        Public Property NearView As Boolean
        Public Property SafeToDraw As Boolean
        Public Property GuardMessage As String = ""
    End Class

    Public Class DimHolePatternInfo
        Public Property ViewName As String = ""
        Public Property CircleCount As Integer
        Public Property DiameterRaw As Double
        Public Property SymmetryY As Double
        Public Property Symmetric As Boolean
        Public Property TopRow As New List(Of DVGeom2CircleInfo)()
        Public Property BottomRow As New List(Of DVGeom2CircleInfo)()
        Public Property LeftRefVertical As DVGeom2LineInfo
        Public Property RightRefVertical As DVGeom2LineInfo
        Public Property TopRefHorizontal As DVGeom2LineInfo
        Public Property ChainD1 As Double
        Public Property ChainD2 As Double
        Public Property ChainD3 As Double
        Public Property ChainD4 As Double
        Public Property TopRowYDim As Double
        Public Property NoteText As String = ""
        Public Property Reason As String = ""
    End Class
End Namespace
