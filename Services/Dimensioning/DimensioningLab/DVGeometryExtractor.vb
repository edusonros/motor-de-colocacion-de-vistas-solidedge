Option Strict Off

Imports System.Globalization
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Text
Imports SolidEdgeDraft

Namespace DimensioningLab

    Public Class DVGeometryExtractor
        Private ReadOnly _log As DVGeometryAuditLogger
        Private _snapshot As DVGeometrySnapshot
        Private _entitySeq As Integer

        Private Shared ReadOnly DirectCollectionSpecs As DVCollectionSpec() = {
            New DVCollectionSpec("DVLines2d", "DVLine2d", "[DVGEOM][ENTITY][LINE]"),
            New DVCollectionSpec("DVArcs2d", "DVArc2d", "[DVGEOM][ENTITY][ARC]"),
            New DVCollectionSpec("DVCircles2d", "DVCircle2d", "[DVGEOM][ENTITY][CIRCLE]"),
            New DVCollectionSpec("DVEllipses2d", "DVEllipse2d", "[DVGEOM][ENTITY][ELLIPSE]"),
            New DVCollectionSpec("DVEllipticalArcs2d", "DVEllipticalArc2d", "[DVGEOM][ENTITY][ELLIPTICAL_ARC]"),
            New DVCollectionSpec("DVLineStrings2d", "DVLineString2d", "[DVGEOM][ENTITY][LINESTRING]"),
            New DVCollectionSpec("DVPoints2d", "DVPoint2d", "[DVGEOM][ENTITY][POINT]"),
            New DVCollectionSpec("DVBSplineCurves2d", "DVBSplineCurve2d", "[DVGEOM][ENTITY][BSPLINE]")
        }

        Public Sub New(logger As DVGeometryAuditLogger)
            _log = If(logger, New DVGeometryAuditLogger())
        End Sub

        Public Function ExtractFromDraft(draftDoc As DraftDocument) As DVGeometrySnapshot
            _log.Log("[DVGEOM][ENTER]")
            _snapshot = New DVGeometrySnapshot()
            _entitySeq = 0
            If draftDoc Is Nothing Then
                _log.Log("[DVGEOM][DOC] DraftDocument Nothing")
                Return _snapshot
            End If

            _snapshot.DftPath = SafeText(SafeGetProperty(draftDoc, "FullName", "DraftDocument"))
            _log.Log("[DVGEOM][DOC] path=" & _snapshot.DftPath)

            Dim sheets As Object = SafeGetProperty(draftDoc, "Sheets", "DraftDocument")
            Dim sheetCount As Integer = SafeGetCount(sheets, "DraftDocument.Sheets")
            _snapshot.Summary.SheetCount = sheetCount
            For i As Integer = 1 To sheetCount
                Dim sheet As Object = SafeItem(sheets, i, "Sheets")
                If sheet Is Nothing Then Continue For
                Dim shInfo = ExtractFromSheet(sheet)
                shInfo.SheetIndex = i
                _snapshot.Sheets.Add(shInfo)
            Next

            _snapshot.Summary.ComErrorCount = _log.ComErrors.Count
            _log.Log("[DVGEOM][SUMMARY][DOC] sheets=" & _snapshot.Summary.SheetCount.ToString(CultureInfo.InvariantCulture) &
                     " views=" & _snapshot.Summary.DrawingViewCount.ToString(CultureInfo.InvariantCulture) &
                     " modelMembers=" & _snapshot.Summary.ModelMemberCount.ToString(CultureInfo.InvariantCulture) &
                     " comErrors=" & _snapshot.Summary.ComErrorCount.ToString(CultureInfo.InvariantCulture))
            _log.Log("[DVGEOM][END]")
            Return _snapshot
        End Function

        Public Function ExtractFromSheet(sheet As Object) As DVSheetInfo
            Dim info As New DVSheetInfo()
            info.SheetName = SafeText(SafeGetProperty(sheet, "Name", "Sheet"))
            info.SheetNumber = SafeText(SafeGetProperty(sheet, "Number", "Sheet"))
            _log.Log("[DVGEOM][SHEET] name=" & info.SheetName)

            Dim views As Object = SafeGetProperty(sheet, "DrawingViews", "Sheet")
            Dim count As Integer = SafeGetCount(views, "Sheet.DrawingViews")
            For i As Integer = 1 To count
                Dim dv As Object = SafeItem(views, i, "DrawingViews")
                If dv Is Nothing Then Continue For
                Dim viewInfo = ExtractFromDrawingView(sheet, dv)
                viewInfo.SheetName = info.SheetName
                viewInfo.ViewIndex = i
                info.DrawingViews.Add(viewInfo)
                _snapshot.Summary.DrawingViewCount += 1
            Next
            _log.Log("[DVGEOM][SUMMARY][SHEET] name=" & info.SheetName &
                     " views=" & info.DrawingViews.Count.ToString(CultureInfo.InvariantCulture))
            Return info
        End Function

        Public Function ExtractFromDrawingView(sheet As Object, drawingView As Object) As DVViewInfo
            Dim v As New DVViewInfo()
            v.ViewName = SafeText(SafeGetProperty(drawingView, "Name", "DrawingView"))
            _log.Log("[DVGEOM][VIEW] name=" & v.ViewName)
            v.ViewType = SafeText(SafeGetProperty(drawingView, "ViewType", "DrawingView"))
            v.DrawingViewType = SafeText(SafeGetProperty(drawingView, "DrawingViewType", "DrawingView"))
            v.ScaleFactor = FirstNonEmpty(SafeText(SafeGetProperty(drawingView, "Scale", "DrawingView")),
                                          SafeText(SafeGetProperty(drawingView, "ScaleFactor", "DrawingView")))
            v.RotationAngle = FirstNonEmpty(SafeText(SafeGetProperty(drawingView, "Angle", "DrawingView")),
                                            SafeText(SafeCallMethod(drawingView, "GetRotationAngle", "DrawingView")))
            v.IsUpToDate = SafeText(SafeGetProperty(drawingView, "IsUpToDate", "DrawingView"))
            v.ModelLinkFileName = TryModelLinkFileName(drawingView)
            v.ViewOrientation = TryViewOrientation(drawingView)

            Dim ox As Double = 0R, oy As Double = 0R
            If TryGetOrigin(drawingView, ox, oy) Then
                v.OriginX = ox : v.OriginY = oy
                _log.Log("[DVGEOM][VIEW][ORIGIN] view=" & v.ViewName & " x=" & F(ox) & " y=" & F(oy))
            End If

            Dim r = TryGetRange(drawingView, "DrawingView")
            If r IsNot Nothing Then
                v.RangeMinX = r.MinX : v.RangeMinY = r.MinY : v.RangeMaxX = r.MaxX : v.RangeMaxY = r.MaxY
                _log.Log("[DVGEOM][VIEW][RANGE] view=" & v.ViewName & " range=" & r.ToText())
            End If
            _log.Log("[DVGEOM][VIEW][TRANSFORM_AVAILABLE] view=" & v.ViewName & " ViewToSheet=True SheetToView=True ModelToView=True")

            v.DirectEntities.AddRange(ExtractDrawingViewDirectCollections(drawingView))
            v.GraphicMembers.AddRange(ExtractGraphicMembersInternal(drawingView, "DrawingView", v.ViewName, v.SheetName, v.ViewName, "", Nothing, v.DirectEntities))

            Dim members As Object = SafeGetProperty(drawingView, "ModelMembers", "DrawingView")
            Dim memberCount As Integer = SafeGetCount(members, "DrawingView.ModelMembers")
            For i As Integer = 1 To memberCount
                Dim mm As Object = SafeItem(members, i, "ModelMembers")
                If mm Is Nothing Then Continue For
                v.ModelMembers.Add(ExtractFromModelMember(drawingView, mm, 0))
            Next
            _log.Log("[DVGEOM][SUMMARY][VIEW] view=" & v.ViewName &
                     " directEntities=" & v.DirectEntities.Count.ToString(CultureInfo.InvariantCulture) &
                     " modelMembers=" & v.ModelMembers.Count.ToString(CultureInfo.InvariantCulture))
            Return v
        End Function

        Public Function ExtractFromModelMember(drawingView As Object, modelMember As Object, depth As Integer) As DVModelMemberInfo
            Dim mm As New DVModelMemberInfo()
            mm.Depth = depth
            mm.ViewName = SafeText(SafeGetProperty(drawingView, "Name", "DrawingView"))
            mm.ComponentName = SafeText(SafeGetProperty(modelMember, "ComponentName", "ModelMember"))
            mm.FileName = SafeText(SafeGetProperty(modelMember, "FileName", "ModelMember"))
            mm.ComponentType = SafeText(SafeGetProperty(modelMember, "ComponentType", "ModelMember"))
            mm.DisplayType = SafeText(SafeGetProperty(modelMember, "DisplayType", "ModelMember"))
            mm.IsFlat = SafeText(SafeGetProperty(modelMember, "IsFlat", "ModelMember"))
            mm.IsSimplified = SafeText(SafeGetProperty(modelMember, "IsSimplified", "ModelMember"))
            mm.IsAlternatePosition = SafeText(SafeGetProperty(modelMember, "IsAlternatePosition", "ModelMember"))
            _snapshot.Summary.ModelMemberCount += 1
            _log.Log("[DVGEOM][MODELMEMBER] view=" & mm.ViewName & " depth=" & depth.ToString(CultureInfo.InvariantCulture) &
                     " component=" & mm.ComponentName & " file=" & mm.FileName)

            mm.Range2d = TryGetModelMemberRange(modelMember, "GetRange2d", "[DVGEOM][MODELMEMBER][RANGE2D]")
            mm.Range3d = TryGetModelMemberRange(modelMember, "GetRange3d", "[DVGEOM][MODELMEMBER][RANGE3D]")
            mm.Entities.AddRange(ExtractModelMemberCollections(drawingView, modelMember))
            mm.GraphicMembers.AddRange(ExtractGraphicMembersInternal(modelMember, "ModelMember", mm.ComponentName, "", mm.ViewName, mm.ComponentName, mm.FileName, mm.Entities))

            Dim children As Object = SafeGetProperty(modelMember, "ModelMembers", "ModelMember")
            Dim childCount As Integer = SafeGetCount(children, "ModelMember.ModelMembers")
            _log.Log("[DVGEOM][MODELMEMBER][CHILDREN] component=" & mm.ComponentName & " count=" & childCount.ToString(CultureInfo.InvariantCulture))
            For i As Integer = 1 To childCount
                Dim child As Object = SafeItem(children, i, "ModelMembers")
                If child Is Nothing Then Continue For
                mm.ChildModelMembers.Add(ExtractFromModelMember(drawingView, child, depth + 1))
            Next
            Return mm
        End Function

        Public Function ExtractDrawingViewDirectCollections(drawingView As Object) As List(Of DVEntityInfo)
            Dim out As New List(Of DVEntityInfo)()
            ExtractOwnerCollections(drawingView, "DrawingView", drawingView, "", "", out)
            Return out
        End Function

        Public Function ExtractModelMemberCollections(drawingView As Object, modelMember As Object) As List(Of DVEntityInfo)
            Dim out As New List(Of DVEntityInfo)()
            Dim mmName As String = SafeText(SafeGetProperty(modelMember, "ComponentName", "ModelMember"))
            Dim mmFile As String = SafeText(SafeGetProperty(modelMember, "FileName", "ModelMember"))
            ExtractOwnerCollections(modelMember, "ModelMember", drawingView, mmName, mmFile, out)
            Return out
        End Function

        Public Function ExtractGraphicMembers(owner As Object) As List(Of DVGraphicMemberInfo)
            Return ExtractGraphicMembersInternal(owner, "Unknown", "", "", "", "", "", Nothing)
        End Function

        Private Sub ExtractOwnerCollections(owner As Object, ownerKind As String, drawingView As Object, modelMemberName As String, modelMemberFile As String, out As List(Of DVEntityInfo))
            For Each spec In DirectCollectionSpecs
                _log.Log("[DVGEOM][COLLECTION][TRY] owner=" & ownerKind & " collection=" & spec.CollectionName)
                Dim col As Object = SafeGetProperty(owner, spec.CollectionName, ownerKind)
                Dim count As Integer = SafeGetCount(col, ownerKind & "." & spec.CollectionName)
                If col Is Nothing Then
                    _log.Log("[DVGEOM][COLLECTION][FAIL] owner=" & ownerKind & " collection=" & spec.CollectionName)
                    Continue For
                End If
                _log.Log("[DVGEOM][COLLECTION][OK] owner=" & ownerKind & " collection=" & spec.CollectionName & " count=" & count.ToString(CultureInfo.InvariantCulture))
                For i As Integer = 1 To count
                    Dim ent As Object = SafeItem(col, i, spec.CollectionName)
                    If ent Is Nothing Then Continue For
                    Dim info = ExtractEntity(drawingView, ent, spec.EntityKind, i, modelMemberName, modelMemberFile)
                    out.Add(info)
                    _snapshot.Summary.AddEntity(info.EntityKind)
                    _log.Log(spec.LogTag & " uid=" & info.EntityUid & " idx=" & i.ToString(CultureInfo.InvariantCulture) & " points=" & info.ReferencePoints.Count.ToString(CultureInfo.InvariantCulture))
                Next
            Next
        End Sub

        Private Function ExtractEntity(drawingView As Object, entity As Object, kind As String, index As Integer, modelMemberName As String, modelMemberFile As String) As DVEntityInfo
            Dim e As New DVEntityInfo()
            _entitySeq += 1
            e.EntityUid = "E" & _entitySeq.ToString("000000", CultureInfo.InvariantCulture)
            e.EntityKind = kind
            e.EntityIndex = index
            e.ViewName = SafeText(SafeGetProperty(drawingView, "Name", "DrawingView"))
            e.DrawingViewName = e.ViewName
            e.ModelMemberName = modelMemberName
            e.ModelMemberFileName = modelMemberFile
            e.Name = SafeText(SafeGetProperty(entity, "Name", kind))
            e.Key = SafeText(SafeGetProperty(entity, "Key", kind))
            e.Type = SafeText(SafeGetProperty(entity, "Type", kind))
            e.EdgeType = SafeText(SafeGetProperty(entity, "EdgeType", kind))
            e.ReferenceExists = SafeGetProperty(entity, "Reference", kind) IsNot Nothing
            e.ReferenceKeyHex = TryGetReferenceKey(entity)
            e.KeyPointCount = TryGetKeyPointCount(entity)
            AddRawProperties(e, entity)
            Dim rng = TryGetRange(entity, kind)
            If rng IsNot Nothing Then
                e.RawRangeMinX = rng.MinX : e.RawRangeMinY = rng.MinY : e.RawRangeMaxX = rng.MaxX : e.RawRangeMaxY = rng.MaxY
                Dim p1 = ConvertViewPointToSheet(drawingView, rng.MinX, rng.MinY)
                Dim p2 = ConvertViewPointToSheet(drawingView, rng.MaxX, rng.MaxY)
                If p1.Success Then e.SheetRangeMinX = p1.XSheet : e.SheetRangeMinY = p1.YSheet
                If p2.Success Then e.SheetRangeMaxX = p2.XSheet : e.SheetRangeMaxY = p2.YSheet
            End If
            BuildReferencePoints(drawingView, entity, e)
            TryGetKeyPoints(drawingView, entity, e)
            ClassifyEntity(e)
            Return e
        End Function

        Public Sub BuildReferencePoints(entityInfo As DVEntityInfo)
            ' Sobrecarga pública solicitada para futuras pruebas; la extracción real necesita DrawingView y entidad COM.
            If entityInfo Is Nothing Then Return
        End Sub

        Private Sub BuildReferencePoints(drawingView As Object, entity As Object, e As DVEntityInfo)
            Select Case e.EntityKind
                Case "DVLine2d"
                    AddMethodPoint(drawingView, entity, e, "StartPoint", 0, "GetStartPoint")
                    AddMethodPoint(drawingView, entity, e, "EndPoint", 0, "GetEndPoint")
                    AddMidPointIfPossible(drawingView, e)
                Case "DVArc2d", "DVEllipticalArc2d"
                    AddMethodPoint(drawingView, entity, e, "CenterPoint", 0, "GetCenterPoint")
                    AddMethodPoint(drawingView, entity, e, "StartPoint", 0, "GetStartPoint")
                    AddMethodPoint(drawingView, entity, e, "EndPoint", 0, "GetEndPoint")
                Case "DVCircle2d", "DVEllipse2d"
                    AddMethodPoint(drawingView, entity, e, "CenterPoint", 0, "GetCenterPoint")
                    If e.EntityKind = "DVCircle2d" Then AddCircleQuadrants(drawingView, e)
                Case "DVPoint2d"
                    AddMethodPoint(drawingView, entity, e, "Point", 0, "GetPoint")
                Case "DVLineString2d"
                    AddVertices(drawingView, entity, e)
                    AddMethodPoint(drawingView, entity, e, "CenterPoint", 0, "GetCentroid")
                Case "DVBSplineCurve2d"
                    AddMethodPoint(drawingView, entity, e, "CenterPoint", 0, "GetCentroid")
                    AddIndexedPoints(drawingView, entity, e, "BSplineNode", "GetNode", "NodeCount")
                    AddIndexedPoints(drawingView, entity, e, "BSplinePole", "GetPole", "PoleCount")
            End Select
            AddRangePoints(drawingView, e)
        End Sub

        Public Function ConvertViewPointToSheet(drawingView As Object, xView As Double, yView As Double) As DVReferencePointInfo
            Dim p As New DVReferencePointInfo With {.XView = xView, .YView = yView, .SourceMethod = "ViewToSheet"}
            If drawingView Is Nothing Then Return p
            _log.Log("[DVGEOM][COORD][VIEW_TO_SHEET][TRY] x=" & F(xView) & " y=" & F(yView))
            Try
                Dim xs As Double = 0R, ys As Double = 0R
                CallByName(drawingView, "ViewToSheet", CallType.Method, xView, yView, xs, ys)
                p.XSheet = xs : p.YSheet = ys : p.Success = True
                _log.Log("[DVGEOM][COORD][VIEW_TO_SHEET][OK] xs=" & F(xs) & " ys=" & F(ys))
            Catch ex As Exception
                p.Success = False
                p.ErrorMessage = ex.Message
                _log.LogCom("[DVGEOM][COORD][VIEW_TO_SHEET][FAIL]", "DrawingView", "ViewToSheet", ex)
            End Try
            Return p
        End Function

        Public Function TryGetRange(entity As Object) As String
            Dim r = TryGetRange(entity, "Entity")
            If r Is Nothing Then Return ""
            Return r.ToText()
        End Function

        Private Function TryGetRange(entity As Object, objectName As String) As Range2
            If entity Is Nothing Then Return Nothing
            Try
                Dim x1 As Double = 0R, y1 As Double = 0R, x2 As Double = 0R, y2 As Double = 0R
                CallByName(entity, "Range", CallType.Method, x1, y1, x2, y2)
                Return New Range2(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2))
            Catch ex As Exception
                _log.LogCom("TryGetRange", objectName, "Range", ex)
                Return Nothing
            End Try
        End Function

        Public Function TryGetReferenceKey(entity As Object) As String
            If entity Is Nothing Then Return ""
            _log.Log("[DVGEOM][REFERENCE][TRY]")
            Try
                Dim fullName As String = ""
                Dim bytes() As Byte = Nothing
                Dim keySize As Long = 0
                CallByName(entity, "GetReferenceKey", CallType.Method, fullName, bytes, keySize)
                Dim hex As String = BytesToHex(bytes, CInt(Math.Min(If(bytes Is Nothing, 0, bytes.Length), Math.Max(0, keySize))))
                _log.Log("[DVGEOM][REFERENCE][OK] fullName=" & fullName & " bytes=" & hex.Length.ToString(CultureInfo.InvariantCulture))
                Return hex
            Catch ex As Exception
                _log.LogCom("[DVGEOM][REFERENCE][FAIL]", "DVEntity", "GetReferenceKey", ex)
                Return ""
            End Try
        End Function

        Public Sub TryGetKeyPoints(entity As Object)
            Dim dummy As New DVEntityInfo()
            TryGetKeyPoints(Nothing, entity, dummy)
        End Sub

        Private Sub TryGetKeyPoints(drawingView As Object, entity As Object, e As DVEntityInfo)
            If entity Is Nothing OrElse e Is Nothing OrElse Not e.KeyPointCount.HasValue Then Return
            For i As Integer = 1 To e.KeyPointCount.Value
                _log.Log("[DVGEOM][KEYPOINT][TRY] uid=" & e.EntityUid & " index=" & i.ToString(CultureInfo.InvariantCulture))
                Try
                    Dim x As Double = 0R, y As Double = 0R, z As Double = 0R
                    Dim kpType As Object = Nothing
                    Dim handleType As Long = 0
                    CallByName(entity, "GetKeyPoint", CallType.Method, CLng(i), x, y, z, kpType, handleType)
                    AddPoint(drawingView, e, "KeyPoint", i, x, y, "GetKeyPoint", True, "")
                    e.RawProperties("KeyPoint" & i.ToString(CultureInfo.InvariantCulture) & "Type") = SafeText(kpType)
                    _log.Log("[DVGEOM][KEYPOINT][OK] uid=" & e.EntityUid & " index=" & i.ToString(CultureInfo.InvariantCulture))
                Catch ex As Exception
                    e.ErrorCount += 1
                    _log.LogCom("[DVGEOM][KEYPOINT][FAIL]", e.EntityKind, "GetKeyPoint", ex)
                End Try
            Next
        End Sub

        Private Function TryGetKeyPointCount(entity As Object) As Integer?
            Dim v = SafeGetProperty(entity, "KeyPointCount", "DVEntity")
            If v Is Nothing Then Return Nothing
            Try
                Return Convert.ToInt32(v, CultureInfo.InvariantCulture)
            Catch
                Return Nothing
            End Try
        End Function

        Private Sub AddRawProperties(e As DVEntityInfo, entity As Object)
            For Each prop In {"Length", "Angle", "Radius", "Diameter", "Circumference", "Area", "StartAngle", "SweepAngle", "Orientation", "MajorRadius", "MinorRadius", "MinorMajorRatio", "RotationAngle", "VertexCount", "Closed", "NodeCount", "PoleCount", "Order", "Form"}
                Dim v = SafeGetProperty(entity, prop, e.EntityKind, logFailure:=False)
                If v IsNot Nothing Then e.RawProperties(prop) = SafeText(v)
            Next
        End Sub

        Private Sub AddMethodPoint(drawingView As Object, entity As Object, e As DVEntityInfo, kind As String, idx As Integer, methodName As String)
            Try
                Dim x As Double = 0R, y As Double = 0R
                CallByName(entity, methodName, CallType.Method, x, y)
                AddPoint(drawingView, e, kind, idx, x, y, methodName, True, "")
            Catch ex As Exception
                e.ErrorCount += 1
                AddFailedPoint(e, kind, idx, methodName, ex.Message)
                _log.LogCom("BuildReferencePoints", e.EntityKind, methodName, ex)
            End Try
        End Sub

        Private Sub AddMidPointIfPossible(drawingView As Object, e As DVEntityInfo)
            Dim sp = e.ReferencePoints.FirstOrDefault(Function(p) p.PointKind = "StartPoint" AndAlso p.Success)
            Dim ep = e.ReferencePoints.FirstOrDefault(Function(p) p.PointKind = "EndPoint" AndAlso p.Success)
            If sp Is Nothing OrElse ep Is Nothing OrElse Not sp.XView.HasValue OrElse Not ep.XView.HasValue Then Return
            AddPoint(drawingView, e, "MidPoint", 0, (sp.XView.Value + ep.XView.Value) / 2.0R, (sp.YView.Value + ep.YView.Value) / 2.0R, "Calculated", True, "")
        End Sub

        Private Sub AddCircleQuadrants(drawingView As Object, e As DVEntityInfo)
            Dim cp = e.ReferencePoints.FirstOrDefault(Function(p) p.PointKind = "CenterPoint" AndAlso p.Success)
            If cp Is Nothing OrElse Not cp.XView.HasValue Then Return
            Dim radius As Double = 0R
            If Not Double.TryParse(GetRaw(e, "Radius"), NumberStyles.Any, CultureInfo.InvariantCulture, radius) OrElse radius <= 0 Then Return
            AddPoint(drawingView, e, "CircleQuadrant0", 0, cp.XView.Value + radius, cp.YView.Value, "Calculated", True, "")
            AddPoint(drawingView, e, "CircleQuadrant90", 90, cp.XView.Value, cp.YView.Value + radius, "Calculated", True, "")
            AddPoint(drawingView, e, "CircleQuadrant180", 180, cp.XView.Value - radius, cp.YView.Value, "Calculated", True, "")
            AddPoint(drawingView, e, "CircleQuadrant270", 270, cp.XView.Value, cp.YView.Value - radius, "Calculated", True, "")
        End Sub

        Private Sub AddRangePoints(drawingView As Object, e As DVEntityInfo)
            If Not e.RawRangeMinX.HasValue Then Return
            AddPoint(drawingView, e, "RangeMin", 0, e.RawRangeMinX.Value, e.RawRangeMinY.Value, "Range", True, "")
            AddPoint(drawingView, e, "RangeMax", 0, e.RawRangeMaxX.Value, e.RawRangeMaxY.Value, "Range", True, "")
            AddPoint(drawingView, e, "RangeCenter", 0, (e.RawRangeMinX.Value + e.RawRangeMaxX.Value) / 2.0R, (e.RawRangeMinY.Value + e.RawRangeMaxY.Value) / 2.0R, "Calculated", True, "")
        End Sub

        Private Sub AddVertices(drawingView As Object, entity As Object, e As DVEntityInfo)
            Dim count As Integer = 0
            Integer.TryParse(GetRaw(e, "VertexCount"), NumberStyles.Any, CultureInfo.InvariantCulture, count)
            If count <= 0 Then count = 512
            For i As Integer = 1 To count
                Try
                    Dim x As Double = 0R, y As Double = 0R
                    CallByName(entity, "GetVertex", CallType.Method, CLng(i), x, y)
                    AddPoint(drawingView, e, "Vertex", i, x, y, "GetVertex", True, "")
                Catch ex As Exception
                    If i = 1 Then
                        e.ErrorCount += 1
                        _log.LogCom("AddVertices", e.EntityKind, "GetVertex", ex)
                    End If
                    Exit For
                End Try
            Next
        End Sub

        Private Sub AddIndexedPoints(drawingView As Object, entity As Object, e As DVEntityInfo, kind As String, methodName As String, countProperty As String)
            Dim count As Integer = 0
            Integer.TryParse(GetRaw(e, countProperty), NumberStyles.Any, CultureInfo.InvariantCulture, count)
            For i As Integer = 1 To count
                Try
                    Dim x As Double = 0R, y As Double = 0R
                    CallByName(entity, methodName, CallType.Method, CLng(i), x, y)
                    AddPoint(drawingView, e, kind, i, x, y, methodName, True, "")
                Catch ex As Exception
                    e.ErrorCount += 1
                    _log.LogCom("AddIndexedPoints", e.EntityKind, methodName, ex)
                    Exit For
                End Try
            Next
        End Sub

        Private Sub AddPoint(drawingView As Object, e As DVEntityInfo, pointKind As String, index As Integer, x As Double, y As Double, sourceMethod As String, success As Boolean, err As String)
            Dim p = ConvertViewPointToSheet(drawingView, x, y)
            p.PointKind = pointKind
            p.Index = index
            p.SourceMethod = sourceMethod
            p.Success = success AndAlso p.Success
            If Not String.IsNullOrWhiteSpace(err) Then p.ErrorMessage = err
            e.ReferencePoints.Add(p)
            _log.Log("[DVGEOM][POINT][ADD] uid=" & e.EntityUid & " kind=" & pointKind & " method=" & sourceMethod & " ok=" & p.Success.ToString(CultureInfo.InvariantCulture))
        End Sub

        Private Sub AddFailedPoint(e As DVEntityInfo, pointKind As String, index As Integer, sourceMethod As String, err As String)
            e.ReferencePoints.Add(New DVReferencePointInfo With {.PointKind = pointKind, .Index = index, .SourceMethod = sourceMethod, .Success = False, .ErrorMessage = If(err, "")})
        End Sub

        Private Sub ClassifyEntity(e As DVEntityInfo)
            If e.EntityKind <> "DVLine2d" Then Return
            Dim sp = e.ReferencePoints.FirstOrDefault(Function(p) p.PointKind = "StartPoint" AndAlso p.Success)
            Dim ep = e.ReferencePoints.FirstOrDefault(Function(p) p.PointKind = "EndPoint" AndAlso p.Success)
            If sp Is Nothing OrElse ep Is Nothing OrElse Not sp.XView.HasValue OrElse Not ep.XView.HasValue Then Return
            Dim dx = Math.Abs(ep.XView.Value - sp.XView.Value)
            Dim dy = Math.Abs(ep.YView.Value - sp.YView.Value)
            Dim len = Math.Sqrt(dx * dx + dy * dy)
            Dim tol = Math.Max(len * 0.001R, 0.0000001R)
            If len < tol Then
                e.OrientationClass = "Tiny"
            ElseIf dy < tol Then
                e.OrientationClass = "Horizontal"
            ElseIf dx < tol Then
                e.OrientationClass = "Vertical"
            Else
                e.OrientationClass = "Oblique"
            End If
        End Sub

        Private Function ExtractGraphicMembersInternal(owner As Object, ownerKind As String, ownerName As String, sheetName As String, viewName As String, modelMemberName As String, modelMemberFile As String, entitySink As List(Of DVEntityInfo)) As List(Of DVGraphicMemberInfo)
            Dim out As New List(Of DVGraphicMemberInfo)()
            _log.Log("[DVGEOM][COLLECTION][TRY] owner=" & ownerKind & " collection=GraphicMembers")
            Dim col = SafeGetProperty(owner, "GraphicMembers", ownerKind)
            Dim count = SafeGetCount(col, ownerKind & ".GraphicMembers")
            If col Is Nothing Then Return out
            _log.Log("[DVGEOM][COLLECTION][OK] owner=" & ownerKind & " collection=GraphicMembers count=" & count.ToString(CultureInfo.InvariantCulture))
            For i As Integer = 1 To count
                Dim gm = SafeItem(col, i, "GraphicMembers")
                If gm Is Nothing Then Continue For
                Dim g As New DVGraphicMemberInfo With {
                    .OwnerKind = ownerKind,
                    .OwnerName = ownerName,
                    .Index = i,
                    .TypeName = SafeTypeName(gm),
                    .Key = SafeText(SafeGetProperty(gm, "Key", "GraphicMember", logFailure:=False))
                }
                g.Range = TryGetRangeText(gm)
                g.ReferenceExists = SafeGetProperty(gm, "Reference", "GraphicMember", logFailure:=False) IsNot Nothing
                g.ReferenceKeyHex = TryGetReferenceKey(gm)
                out.Add(g)
                _snapshot.Summary.GraphicMemberCount += 1
                _log.Log("[DVGEOM][ENTITY][GRAPHIC_MEMBER] owner=" & ownerKind & " index=" & i.ToString(CultureInfo.InvariantCulture) & " type=" & g.TypeName)
                If entitySink IsNot Nothing Then
                    _entitySeq += 1
                    entitySink.Add(New DVEntityInfo With {
                        .EntityUid = "E" & _entitySeq.ToString("000000", CultureInfo.InvariantCulture),
                        .SheetName = sheetName,
                        .ViewName = viewName,
                        .ModelMemberName = modelMemberName,
                        .ModelMemberFileName = If(modelMemberFile, ""),
                        .EntityKind = "GraphicMember",
                        .EntityIndex = i,
                        .Key = g.Key,
                        .ReferenceExists = g.ReferenceExists,
                        .ReferenceKeyHex = g.ReferenceKeyHex,
                        .RawProperties = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {{"TypeName", g.TypeName}, {"Range", g.Range}}
                    })
                End If
            Next
            Return out
        End Function

        Private Function SafeGetProperty(obj As Object, propertyName As String, objectName As String, Optional logFailure As Boolean = True) As Object
            If obj Is Nothing Then Return Nothing
            Try
                Return CallByName(obj, propertyName, CallType.Get)
            Catch ex As Exception
                If logFailure Then _log.LogCom("SafeGetProperty", objectName, propertyName, ex)
                Return Nothing
            End Try
        End Function

        Private Function SafeCallMethod(obj As Object, methodName As String, objectName As String, ParamArray args As Object()) As Object
            If obj Is Nothing Then Return Nothing
            Try
                Return CallByName(obj, methodName, CallType.Method, args)
            Catch ex As Exception
                _log.LogCom("SafeCallMethod", objectName, methodName, ex)
                Return Nothing
            End Try
        End Function

        Private Function SafeGetCount(collection As Object, context As String) As Integer
            If collection Is Nothing Then Return 0
            Try
                Return Convert.ToInt32(CallByName(collection, "Count", CallType.Get), CultureInfo.InvariantCulture)
            Catch ex As Exception
                _log.LogCom("SafeGetCount", context, "Count", ex)
                Return 0
            End Try
        End Function

        Private Function SafeItem(collection As Object, index As Integer, context As String) As Object
            If collection Is Nothing Then Return Nothing
            Try
                Return CallByName(collection, "Item", CallType.Method, index)
            Catch ex As Exception
                _log.LogCom("SafeItem", context, "Item", ex)
                Return Nothing
            End Try
        End Function

        Private Function TryModelLinkFileName(drawingView As Object) As String
            Dim ml = SafeGetProperty(drawingView, "ModelLink", "DrawingView", logFailure:=False)
            If ml Is Nothing Then Return ""
            Return FirstNonEmpty(SafeText(SafeGetProperty(ml, "FileName", "ModelLink", logFailure:=False)),
                                 SafeText(SafeGetProperty(ml, "FullName", "ModelLink", logFailure:=False)))
        End Function

        Private Function TryViewOrientation(drawingView As Object) As String
            Try
                Dim vx As Double = 0R, vy As Double = 0R, vz As Double = 0R
                Dim lx As Double = 0R, ly As Double = 0R, lz As Double = 0R
                Dim vo As Object = Nothing
                CallByName(drawingView, "ViewOrientation", CallType.Method, vx, vy, vz, lx, ly, lz, vo)
                Return SafeText(vo)
            Catch ex As Exception
                _log.LogCom("TryViewOrientation", "DrawingView", "ViewOrientation", ex)
                Return ""
            End Try
        End Function

        Private Function TryGetOrigin(drawingView As Object, ByRef x As Double, ByRef y As Double) As Boolean
            Try
                CallByName(drawingView, "GetOrigin", CallType.Method, x, y)
                Return True
            Catch ex As Exception
                _log.LogCom("TryGetOrigin", "DrawingView", "GetOrigin", ex)
                Return False
            End Try
        End Function

        Private Function TryGetModelMemberRange(modelMember As Object, methodName As String, tag As String) As String
            Try
                Dim x1 As Double = 0R, y1 As Double = 0R, z1 As Double = 0R, x2 As Double = 0R, y2 As Double = 0R, z2 As Double = 0R
                If methodName = "GetRange2d" Then
                    CallByName(modelMember, methodName, CallType.Method, x1, y1, x2, y2)
                    Dim txt = F(x1) & ";" & F(y1) & ";" & F(x2) & ";" & F(y2)
                    _log.Log(tag & " " & txt)
                    Return txt
                End If
                CallByName(modelMember, methodName, CallType.Method, x1, y1, z1, x2, y2, z2)
                Dim txt3 = F(x1) & ";" & F(y1) & ";" & F(z1) & ";" & F(x2) & ";" & F(y2) & ";" & F(z2)
                _log.Log(tag & " " & txt3)
                Return txt3
            Catch ex As Exception
                _log.LogCom(tag, "ModelMember", methodName, ex)
                Return ""
            End Try
        End Function

        Private Function TryGetRangeText(obj As Object) As String
            Dim r = TryGetRange(obj, SafeTypeName(obj))
            If r Is Nothing Then Return ""
            Return r.ToText()
        End Function

        Private Shared Function SafeText(v As Object) As String
            If v Is Nothing Then Return ""
            Try
                Return Convert.ToString(v, CultureInfo.InvariantCulture)
            Catch
                Return v.ToString()
            End Try
        End Function

        Private Shared Function FirstNonEmpty(a As String, b As String) As String
            If Not String.IsNullOrWhiteSpace(a) Then Return a
            Return If(b, "")
        End Function

        Private Shared Function GetRaw(e As DVEntityInfo, key As String) As String
            If e Is Nothing OrElse e.RawProperties Is Nothing OrElse Not e.RawProperties.ContainsKey(key) Then Return ""
            Return e.RawProperties(key)
        End Function

        Private Shared Function SafeTypeName(obj As Object) As String
            If obj Is Nothing Then Return ""
            Try
                Return obj.GetType().Name
            Catch
                Return ""
            End Try
        End Function

        Private Shared Function BytesToHex(bytes() As Byte, count As Integer) As String
            If bytes Is Nothing OrElse count <= 0 Then Return ""
            Dim sb As New StringBuilder(count * 2)
            For i As Integer = 0 To Math.Min(count, bytes.Length) - 1
                sb.Append(bytes(i).ToString("X2", CultureInfo.InvariantCulture))
            Next
            Return sb.ToString()
        End Function

        Private Shared Function F(v As Double) As String
            Return v.ToString("R", CultureInfo.InvariantCulture)
        End Function

        Private Class DVCollectionSpec
            Public ReadOnly CollectionName As String
            Public ReadOnly EntityKind As String
            Public ReadOnly LogTag As String
            Public Sub New(collectionName As String, entityKind As String, logTag As String)
                Me.CollectionName = collectionName
                Me.EntityKind = entityKind
                Me.LogTag = logTag
            End Sub
        End Class

        Private Class Range2
            Public ReadOnly MinX As Double
            Public ReadOnly MinY As Double
            Public ReadOnly MaxX As Double
            Public ReadOnly MaxY As Double
            Public Sub New(minX As Double, minY As Double, maxX As Double, maxY As Double)
                Me.MinX = minX : Me.MinY = minY : Me.MaxX = maxX : Me.MaxY = maxY
            End Sub
            Public Function ToText() As String
                Return F(MinX) & ";" & F(MinY) & ";" & F(MaxX) & ";" & F(MaxY)
            End Function
        End Class
    End Class

End Namespace
