Option Strict Off

Imports System.Collections.Generic

Namespace CleanDimensioning

    Public Enum CleanDimensionableViewRole
        MainOrPatternView = 0
        OrthographicRight = 1
        OrthographicBelow = 2
        FlatPatternView = 3
        OtherOrthographic = 4
        Isometric = 5
        Unknown = 6
    End Enum

    Public Enum CleanDimensionCandidateKind
        TotalHorizontal = 0
        TotalVertical = 1
        HoleDiameter = 2
        HoleCenterX = 3
        HoleCenterY = 4
        IntersectionDistance = 5
        Radius = 6
        Angle = 7
        FlatSideHorizontal = 8
        FlatSideVertical = 9
    End Enum

    Public Class CleanDimensioningRunResult
        Public Property Success As Boolean
        Public Property Reason As String = ""
        Public Property StudyPath As String = ""
        Public Property SdkMatrixPath As String = ""
        Public Property ExecutionPath As String = ""
        Public Property ViewCount As Integer
        Public Property SelectedViewCount As Integer
        Public Property CandidateCount As Integer
        Public Property CreatedCount As Integer
        Public Property FailedCount As Integer
        Public Property PromptText As String = ""
        Public Property Views As New List(Of DimensionableViewInfo)()
        Public Property Plan As CleanDimensioningPlan
    End Class

    Public Class CleanDimensionDeleteResult
        Public Property Success As Boolean
        Public Property Reason As String = ""
        Public Property SheetCount As Integer
        Public Property DeletedCount As Integer
        Public Property FailedCount As Integer
    End Class

    Public Class DimensionableViewInfo
        Public Property ViewIndex As Integer
        Public Property ViewName As String = ""
        Public Property SheetName As String = ""
        Public Property ScaleFactor As Double
        Public Property RotationAngle As Double
        Public Property SheetMinX As Double
        Public Property SheetMinY As Double
        Public Property SheetMaxX As Double
        Public Property SheetMaxY As Double
        Public Property RawMinX As Double
        Public Property RawMinY As Double
        Public Property RawMaxX As Double
        Public Property RawMaxY As Double
        Public Property WidthSheet As Double
        Public Property HeightSheet As Double
        Public Property WidthRaw As Double
        Public Property HeightRaw As Double
        Public Property HorizontalLinesCount As Integer
        Public Property VerticalLinesCount As Integer
        Public Property InclinedLinesCount As Integer
        Public Property CirclesCount As Integer
        Public Property ArcsCount As Integer
        Public Property UsableGeometryCount As Integer
        Public Property RoleCandidate As CleanDimensionableViewRole = CleanDimensionableViewRole.Unknown
        Public Property RoleReason As String = ""
        Public Property SkipReason As String = ""
        Public Property IsDimensionable As Boolean
        Public Property IsSmallDetailView As Boolean
        Public Property SmallDetailReason As String = ""
        Public Property ViewObject As Object
        Public Property SheetObject As Object
    End Class

    Public Class CleanViewGeometryStudy
        Public Property View As DimensionableViewInfo
        Public Property Lines As New List(Of CleanLineStudy)()
        Public Property Circles As New List(Of CleanCircleStudy)()
        Public Property Arcs As New List(Of CleanArcStudy)()
        Public Property Slots As New List(Of CleanSlotStudy)()
        Public Property References As New CleanExteriorReferenceSet()
        Public Property HolePattern As New CleanHolePatternStudy()
        Public Property Candidates As New List(Of CleanPlannedDimension)()
        Public Property Warnings As New List(Of String)()
    End Class

    Public Class CleanLineStudy
        Public Property Index As Integer
        Public Property Orientation As String = ""
        Public Property RawStartX As Double
        Public Property RawStartY As Double
        Public Property RawEndX As Double
        Public Property RawEndY As Double
        Public Property SheetStartX As Double
        Public Property SheetStartY As Double
        Public Property SheetEndX As Double
        Public Property SheetEndY As Double
        Public Property LengthRaw As Double
        Public Property LengthSheet As Double
        Public Property RawMinX As Double
        Public Property RawMinY As Double
        Public Property RawMaxX As Double
        Public Property RawMaxY As Double
        Public Property SheetMinX As Double
        Public Property SheetMinY As Double
        Public Property SheetMaxX As Double
        Public Property SheetMaxY As Double
        Public Property IsExteriorCandidate As Boolean
        Public Property ExteriorRole As String = ""
        Public Property SourceObject As Object
        Public Property ReferenceObject As Object
        Public Property ReferenceAvailable As Boolean
        Public Property ErrorMessage As String = ""
    End Class

    Public Class CleanCircleStudy
        Public Property Index As Integer
        Public Property RawCenterX As Double
        Public Property RawCenterY As Double
        Public Property SheetCenterX As Double
        Public Property SheetCenterY As Double
        Public Property DiameterRaw As Double
        Public Property DiameterSheet As Double
        Public Property RawRadius As Double
        Public Property SheetRadius As Double
        Public Property RowId As Integer
        Public Property ColumnId As Integer
        Public Property SourceObject As Object
        Public Property ReferenceObject As Object
        Public Property ReferenceAvailable As Boolean
        Public Property ErrorMessage As String = ""
    End Class

    Public Class CleanArcStudy
        Public Property Index As Integer
        Public Property RawCenterX As Double
        Public Property RawCenterY As Double
        Public Property SheetCenterX As Double
        Public Property SheetCenterY As Double
        Public Property RawRadius As Double
        Public Property SheetRadius As Double
        Public Property RawStartX As Double
        Public Property RawStartY As Double
        Public Property RawEndX As Double
        Public Property RawEndY As Double
        Public Property SheetStartX As Double
        Public Property SheetStartY As Double
        Public Property SheetEndX As Double
        Public Property SheetEndY As Double
        Public Property SourceObject As Object
        Public Property ReferenceObject As Object
        Public Property ReferenceAvailable As Boolean
        Public Property ErrorMessage As String = ""
    End Class

    Public Class CleanSlotStudy
        Public Property Index As Integer
        Public Property RawCenterX As Double
        Public Property RawCenterY As Double
        Public Property SheetCenterX As Double
        Public Property SheetCenterY As Double
        Public Property RawLengthTotal As Double
        Public Property SheetLengthTotal As Double
        Public Property RawStraightLength As Double
        Public Property RawWidth As Double
        Public Property SheetWidth As Double
        Public Property RowId As Integer
        Public Property ColumnId As Integer
        Public Property LeftArc As CleanArcStudy
        Public Property RightArc As CleanArcStudy
        Public Property TopLine As CleanLineStudy
        Public Property BottomLine As CleanLineStudy
        Public Property Confidence As String = ""
        Public Property ErrorMessage As String = ""
    End Class

    Public Class CleanExteriorReferenceSet
        Public Property LeftRef As CleanLineStudy
        Public Property RightRef As CleanLineStudy
        Public Property TopRef As CleanLineStudy
        Public Property BottomRef As CleanLineStudy
    End Class

    Public Class CleanHolePatternStudy
        Public Property HoleCount As Integer
        Public Property RowCount As Integer
        Public Property ColumnCount As Integer
        Public Property DiameterGroupCount As Integer
        Public Property SymmetryX As Boolean
        Public Property SymmetryY As Boolean
        Public Property Summary As String = ""
    End Class

    Public Class CleanPlannedDimension
        Public Property Name As String = ""
        Public Property Kind As CleanDimensionCandidateKind
        Public Property ViewIndex As Integer
        Public Property ViewName As String = ""
        Public Property ExpectedValue As Double
        Public Property FromRole As String = ""
        Public Property ToRole As String = ""
        Public Property RawFromX As Double
        Public Property RawFromY As Double
        Public Property RawToX As Double
        Public Property RawToY As Double
        Public Property SheetFromX As Double
        Public Property SheetFromY As Double
        Public Property SheetToX As Double
        Public Property SheetToY As Double
        Public Property PreferredMethod As String = ""
        Public Property FallbackMethod As String = ""
        Public Property Side As String = ""
        Public Property LaneLevel As Integer
        Public Property Risk As String = ""
        Public Property PlacementReason As String = ""
        Public Property SourceLine1 As CleanLineStudy
        Public Property SourceLine2 As CleanLineStudy
        Public Property SourceCircle1 As CleanCircleStudy
        Public Property SourceCircle2 As CleanCircleStudy
        Public Property BodySheetMinX As Double
        Public Property BodySheetMinY As Double
        Public Property BodySheetMaxX As Double
        Public Property BodySheetMaxY As Double
        Public Property AppliedTrackDistance As Double
        Public Property RangeMinX As Double
        Public Property RangeMinY As Double
        Public Property RangeMaxX As Double
        Public Property RangeMaxY As Double
        Public Property Created As Boolean
        Public Property FailureReason As String = ""
        Public Property CreatedValue As Double
    End Class

    Public Class CleanDimensioningPlan
        Public Property DftPath As String = ""
        Public Property SheetName As String = ""
        Public Property CreatedAt As DateTime = DateTime.Now
        Public Property SmallSideMinimumRaw As Double
        Public Property SmallSideMinimumMm As Double
        Public Property SelectedIndexes As New List(Of Integer)()
        Public Property ViewStudies As New List(Of CleanViewGeometryStudy)()
        Public Property Warnings As New List(Of String)()
        Public ReadOnly Property CandidateCount As Integer
            Get
                Dim n As Integer = 0
                For Each st In ViewStudies
                    If st IsNot Nothing AndAlso st.Candidates IsNot Nothing Then n += st.Candidates.Count
                Next
                Return n
            End Get
        End Property
    End Class

End Namespace
