Option Strict Off

Imports System.Collections.Generic

Namespace DimensioningLab

    Public Class DVGeometrySnapshot
        Public Property DftPath As String = ""
        Public Property CapturedAt As DateTime = DateTime.Now
        Public Property Sheets As New List(Of DVSheetInfo)()
        Public Property Summary As New DVGeometrySummary()
        Public Property LogFolder As String = ""
        Public Property SummaryLogPath As String = ""
        Public Property EntitiesCsvPath As String = ""
        Public Property PointsCsvPath As String = ""
        Public Property ComErrorsPath As String = ""
        Public Property RawJsonPath As String = ""

        Public Function AllEntities() As List(Of DVEntityInfo)
            Dim out As New List(Of DVEntityInfo)()
            For Each sh In Sheets
                If sh Is Nothing OrElse sh.DrawingViews Is Nothing Then Continue For
                For Each v In sh.DrawingViews
                    If v Is Nothing Then Continue For
                    If v.DirectEntities IsNot Nothing Then out.AddRange(v.DirectEntities)
                    CollectModelMemberEntities(v.ModelMembers, out)
                Next
            Next
            Return out
        End Function

        Private Shared Sub CollectModelMemberEntities(items As IList(Of DVModelMemberInfo), out As List(Of DVEntityInfo))
            If items Is Nothing Then Return
            For Each mm In items
                If mm Is Nothing Then Continue For
                If mm.Entities IsNot Nothing Then out.AddRange(mm.Entities)
                CollectModelMemberEntities(mm.ChildModelMembers, out)
            Next
        End Sub
    End Class

    Public Class DVGeometrySummary
        Public Property SheetCount As Integer
        Public Property DrawingViewCount As Integer
        Public Property ModelMemberCount As Integer
        Public Property DVLines2dCount As Integer
        Public Property DVArcs2dCount As Integer
        Public Property DVCircles2dCount As Integer
        Public Property DVEllipses2dCount As Integer
        Public Property DVEllipticalArcs2dCount As Integer
        Public Property DVLineStrings2dCount As Integer
        Public Property DVPoints2dCount As Integer
        Public Property DVBSplineCurves2dCount As Integer
        Public Property GraphicMemberCount As Integer
        Public Property ComErrorCount As Integer

        Public Sub AddEntity(kind As String)
            Select Case If(kind, "")
                Case "DVLine2d" : DVLines2dCount += 1
                Case "DVArc2d" : DVArcs2dCount += 1
                Case "DVCircle2d" : DVCircles2dCount += 1
                Case "DVEllipse2d" : DVEllipses2dCount += 1
                Case "DVEllipticalArc2d" : DVEllipticalArcs2dCount += 1
                Case "DVLineString2d" : DVLineStrings2dCount += 1
                Case "DVPoint2d" : DVPoints2dCount += 1
                Case "DVBSplineCurve2d" : DVBSplineCurves2dCount += 1
                Case "GraphicMember" : GraphicMemberCount += 1
            End Select
        End Sub
    End Class

    Public Class DVSheetInfo
        Public Property SheetName As String = ""
        Public Property SheetIndex As Integer
        Public Property SheetNumber As String = ""
        Public Property DrawingViews As New List(Of DVViewInfo)()
    End Class

    Public Class DVViewInfo
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property ViewIndex As Integer
        Public Property ViewType As String = ""
        Public Property DrawingViewType As String = ""
        Public Property ViewOrientation As String = ""
        Public Property ScaleFactor As String = ""
        Public Property RotationAngle As String = ""
        Public Property OriginX As Double?
        Public Property OriginY As Double?
        Public Property RangeMinX As Double?
        Public Property RangeMinY As Double?
        Public Property RangeMaxX As Double?
        Public Property RangeMaxY As Double?
        Public Property ModelLinkFileName As String = ""
        Public Property IsUpToDate As String = ""
        Public Property ModelMembers As New List(Of DVModelMemberInfo)()
        Public Property DirectEntities As New List(Of DVEntityInfo)()
        Public Property GraphicMembers As New List(Of DVGraphicMemberInfo)()
    End Class

    Public Class DVModelMemberInfo
        Public Property ViewName As String = ""
        Public Property Depth As Integer
        Public Property ComponentName As String = ""
        Public Property FileName As String = ""
        Public Property ComponentType As String = ""
        Public Property DisplayType As String = ""
        Public Property IsFlat As String = ""
        Public Property IsSimplified As String = ""
        Public Property IsAlternatePosition As String = ""
        Public Property Range2d As String = ""
        Public Property Range3d As String = ""
        Public Property Entities As New List(Of DVEntityInfo)()
        Public Property ChildModelMembers As New List(Of DVModelMemberInfo)()
        Public Property GraphicMembers As New List(Of DVGraphicMemberInfo)()
    End Class

    Public Class DVEntityInfo
        Public Property EntityUid As String = ""
        Public Property SheetName As String = ""
        Public Property ViewName As String = ""
        Public Property ModelMemberName As String = ""
        Public Property ModelMemberFileName As String = ""
        Public Property EntityKind As String = "Unknown"
        Public Property EntityIndex As Integer
        Public Property Name As String = ""
        Public Property Key As String = ""
        Public Property Type As String = ""
        Public Property EdgeType As String = ""
        Public Property ReferenceExists As Boolean
        Public Property ReferenceKeyHex As String = ""
        Public Property DrawingViewName As String = ""
        Public Property RawRangeMinX As Double?
        Public Property RawRangeMinY As Double?
        Public Property RawRangeMaxX As Double?
        Public Property RawRangeMaxY As Double?
        Public Property SheetRangeMinX As Double?
        Public Property SheetRangeMinY As Double?
        Public Property SheetRangeMaxX As Double?
        Public Property SheetRangeMaxY As Double?
        Public Property KeyPointCount As Integer?
        Public Property ReferencePoints As New List(Of DVReferencePointInfo)()
        Public Property RawProperties As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public Property OrientationClass As String = ""
        Public Property ErrorCount As Integer

        Public ReadOnly Property ReferenceKeyExists As Boolean
            Get
                Return Not String.IsNullOrWhiteSpace(ReferenceKeyHex)
            End Get
        End Property
    End Class

    Public Class DVReferencePointInfo
        Public Property PointKind As String = "Unknown"
        Public Property Index As Integer
        Public Property XView As Double?
        Public Property YView As Double?
        Public Property XSheet As Double?
        Public Property YSheet As Double?
        Public Property SourceMethod As String = ""
        Public Property Success As Boolean
        Public Property ErrorMessage As String = ""
    End Class

    Public Class DVGraphicMemberInfo
        Public Property OwnerKind As String = ""
        Public Property OwnerName As String = ""
        Public Property Index As Integer
        Public Property TypeName As String = ""
        Public Property Key As String = ""
        Public Property Range As String = ""
        Public Property ReferenceExists As Boolean
        Public Property ReferenceKeyHex As String = ""
    End Class

    Public Class DVComErrorInfo
        Public Property Context As String = ""
        Public Property ObjectName As String = ""
        Public Property MemberName As String = ""
        Public Property HResultHex As String = ""
        Public Property Message As String = ""
        Public Property StackTrace As String = ""
    End Class

End Namespace
