Option Strict Off

Imports Extraer_dft_dxf_flatdxf.DimensioningLab

Namespace DimensioningCore
    Public Enum DimCoreMode
        Preview = 0
        TestOneView = 1
        ApplyAllOrthogonalViews = 2
    End Enum

    Public Class DimCoreResult
        Public Property ViewsEvaluated As Integer
        Public Property ViewsAccepted As Integer
        Public Property DimsTried As Integer
        Public Property DimsOk As Integer
        Public Property DimsFail As Integer
        Public Property ValuesOk As Integer
        Public Property PlacementsOk As Integer
        Public Property PlacementsFail As Integer
        Public Property Success As Boolean
        Public Property Reason As String = ""
    End Class

    Friend Class DimCoreViewCandidate
        Public Property View As DVGeom2ViewInfo
        Public Property Lines As New List(Of DVGeom2LineInfo)()
        Public Property InclinedRatio As Double
        Public ReadOnly Property Name As String
            Get
                Return If(View Is Nothing, "", View.ViewName)
            End Get
        End Property
    End Class

    Friend Class DimCoreLineCandidate
        Public Property Line As DVGeom2LineInfo
        Public Property Ratio As Double
        Public Property Coordinate As Double
    End Class

    Friend Class DimCorePlacementResult
        Public Property Orientation As String = ""
        Public Property Side As String = ""
        Public Property X As Double
        Public Property Y As Double
        Public Property Offset As Double
        Public Property TrackDistance As Double
        Public Property PreferredTrackDistance As Double
        Public Property AlternateTrackDistance As Double
        Public Property OutsideBBox As Boolean
        Public Property InsideUsable As Boolean
    End Class
End Namespace
