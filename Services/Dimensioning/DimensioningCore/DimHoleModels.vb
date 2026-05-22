Option Strict Off

Imports Extraer_dft_dxf_flatdxf.DimensioningLab

Namespace DimensioningCore
    Public Enum DimHoleMode
        Preview = 0
        TestOneCircle = 1
        ApplyCurrentView = 2
    End Enum

    Public Class DimHoleResult
        Public Property Circles As Integer
        Public Property Processed As Integer
        Public Property DiamOk As Integer
        Public Property PosXOk As Integer
        Public Property PosYOk As Integer
        Public Property Fail As Integer
        Public Property Success As Boolean
        Public Property Reason As String = ""
    End Class

    Friend Class DimHoleReferenceSelection
        Public Property VerticalLine As DVGeom2LineInfo
        Public Property HorizontalLine As DVGeom2LineInfo
        Public Property ExpectedX As Double
        Public Property ExpectedY As Double
    End Class
End Namespace
