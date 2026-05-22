Option Strict Off

Imports System.Collections.Generic

Namespace DimensioningLab
    Public Class DVGeom2Snapshot
        Public Property DftPath As String = ""
        Public Property CapturedAt As DateTime = DateTime.Now
        Public Property Summary As New DVGeom2DocSummary()
        Public Property Views As New List(Of DVGeom2ViewInfo)()
        Public Property Lines As New List(Of DVGeom2LineInfo)()
        Public Property LogsFolder As String = ""
        Public Property LinesCsvPath As String = ""
        Public Property SummaryPath As String = ""
    End Class

    Public Class DVGeom2DocSummary
        Public Property SheetCount As Integer
        Public Property ViewCount As Integer
        Public Property LineCount As Integer
        Public Property UsableLineCount As Integer
        Public Property ComErrorCount As Integer
    End Class

    Public Class DVGeom2ViewInfo
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property SheetObject As Object
        Public Property ViewObject As Object
        Public Property ScaleFactor As String = ""
        Public Property RotationAngle As String = ""
        Public Property TotalLines As Integer
        Public Property UsableLines As Integer
        Public Property HorizontalLines As Integer
        Public Property VerticalLines As Integer
        Public Property InclinedLines As Integer
        Public Property DegenerateLines As Integer
        Public Property ErrorCount As Integer
        Public Property RawMinX As Double?
        Public Property RawMinY As Double?
        Public Property RawMaxX As Double?
        Public Property RawMaxY As Double?
        Public Property SheetMinX As Double?
        Public Property SheetMinY As Double?
        Public Property SheetMaxX As Double?
        Public Property SheetMaxY As Double?
    End Class

    Public Class DVGeom2LineInfo
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property SourceLineObject As Object
        Public Property SourceViewObject As Object
        Public Property LineIndex As Integer
        Public Property Orientation As String = "unknown"
        Public Property RawStartX As Double
        Public Property RawStartY As Double
        Public Property RawEndX As Double
        Public Property RawEndY As Double
        Public Property RawDx As Double
        Public Property RawDy As Double
        Public Property RawLength As Double
        Public Property SheetStartX As Double
        Public Property SheetStartY As Double
        Public Property SheetEndX As Double
        Public Property SheetEndY As Double
        Public Property SheetDx As Double
        Public Property SheetDy As Double
        Public Property SheetLength As Double
        Public Property RawRangeMinX As Double
        Public Property RawRangeMinY As Double
        Public Property RawRangeMaxX As Double
        Public Property RawRangeMaxY As Double
        Public Property SheetRangeMinX As Double
        Public Property SheetRangeMinY As Double
        Public Property SheetRangeMaxX As Double
        Public Property SheetRangeMaxY As Double
        Public Property Usable As Boolean
        Public Property ErrorMessage As String = ""
    End Class

    Public Class DVGeom2CircleSnapshot
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property TotalCircles As Integer
        Public Property UsableCircles As Integer
        Public Property ErrorCount As Integer
        Public Property LogsFolder As String = ""
        Public Property CirclesCsvPath As String = ""
        Public Property Circles As New List(Of DVGeom2CircleInfo)()
    End Class

    Public Class DVGeom2CircleInfo
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property SourceCircleObject As Object
        Public Property SourceViewObject As Object
        Public Property CircleIndex As Integer
        Public Property RawCenterX As Double
        Public Property RawCenterY As Double
        Public Property SheetCenterX As Double
        Public Property SheetCenterY As Double
        Public Property RawRadius As Double
        Public Property RawDiameter As Double
        Public Property SheetRadius As Double
        Public Property SheetDiameter As Double
        Public Property RawRangeMinX As Double
        Public Property RawRangeMinY As Double
        Public Property RawRangeMaxX As Double
        Public Property RawRangeMaxY As Double
        Public Property SheetRangeMinX As Double
        Public Property SheetRangeMinY As Double
        Public Property SheetRangeMaxX As Double
        Public Property SheetRangeMaxY As Double
        Public Property DiameterSource As String = ""
        Public Property Usable As Boolean
        Public Property ErrorMessage As String = ""
    End Class
End Namespace
