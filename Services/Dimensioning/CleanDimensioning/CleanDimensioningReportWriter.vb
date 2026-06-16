Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Text

Namespace CleanDimensioning

    Public NotInheritable Class CleanDimensioningReportWriter
        Private Sub New()
        End Sub

        Public Shared Function WriteStudy(plan As CleanDimensioningPlan, outputFolder As String, log As Action(Of String)) As String
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If String.IsNullOrWhiteSpace(outputFolder) Then outputFolder = Environment.CurrentDirectory
            If Not Directory.Exists(outputFolder) Then Directory.CreateDirectory(outputFolder)

            Dim path As String = System.IO.Path.Combine(outputFolder, "dimensioning_study_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".txt")
            Dim sb As New StringBuilder()
            sb.AppendLine("[CLEAN_DIM][STUDY]")
            sb.AppendLine("CreatedAt=" & plan.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
            sb.AppendLine("DftPath=" & plan.DftPath)
            sb.AppendLine("SheetName=" & plan.SheetName)
            sb.AppendLine("SelectedIndexes=" & String.Join(",", plan.SelectedIndexes))
            sb.AppendLine("ViewStudies=" & plan.ViewStudies.Count.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("CandidateDimensions=" & plan.CandidateCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("SmallSideMinimumRaw=" & Fmt(plan.SmallSideMinimumRaw))
            sb.AppendLine("SmallSideMinimumMm=" & Fmt(plan.SmallSideMinimumMm))
            sb.AppendLine()

            For Each st In plan.ViewStudies
                If st Is Nothing OrElse st.View Is Nothing Then Continue For
                AppendViewStudy(sb, st)
            Next

            sb.AppendLine("[GLOBAL_WARNINGS]")
            For Each w In plan.Warnings
                sb.AppendLine(w)
            Next

            File.WriteAllText(path, sb.ToString(), Encoding.UTF8)
            SafeLog(log, "[CLEAN_DIM][STUDY_ARTIFACT] path=" & path)
            SafeLog(log, "[CLEAN_DIM][STUDY_SUMMARY] views=" & plan.ViewStudies.Count.ToString(CultureInfo.InvariantCulture) &
                    " candidates=" & plan.CandidateCount.ToString(CultureInfo.InvariantCulture))
            Return path
        End Function

        Public Shared Function WriteExecution(plan As CleanDimensioningPlan, outputFolder As String, log As Action(Of String)) As String
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If String.IsNullOrWhiteSpace(outputFolder) Then outputFolder = Environment.CurrentDirectory
            If Not Directory.Exists(outputFolder) Then Directory.CreateDirectory(outputFolder)

            Dim path As String = System.IO.Path.Combine(outputFolder, "dimensioning_execution_" & DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) & ".txt")
            Dim sb As New StringBuilder()
            Dim created As Integer = 0
            Dim failed As Integer = 0
            sb.AppendLine("[CLEAN_DIM][EXECUTION]")
            sb.AppendLine("DftPath=" & plan.DftPath)
            sb.AppendLine("SheetName=" & plan.SheetName)
            sb.AppendLine()
            For Each st In plan.ViewStudies
                If st Is Nothing OrElse st.View Is Nothing Then Continue For
                sb.AppendLine("VIEW " & st.View.ViewIndex.ToString(CultureInfo.InvariantCulture) & " - " & st.View.ViewName)
                For Each d In st.Candidates
                    If d.Created Then created += 1 Else failed += 1
                    sb.AppendLine("  " & d.Name &
                                  " method=" & d.PreferredMethod &
                                  " expected=" & Fmt(d.ExpectedValue) &
                                  " created=" & d.Created.ToString() &
                                  " value=" & Fmt(d.CreatedValue) &
                                  " track=" & Fmt(d.AppliedTrackDistance) &
                                  " range=(" & Fmt(d.RangeMinX) & ";" & Fmt(d.RangeMinY) & ")-(" & Fmt(d.RangeMaxX) & ";" & Fmt(d.RangeMaxY) & ")" &
                                  " reason=" & OneLine(d.FailureReason))
                Next
                sb.AppendLine()
            Next
            sb.AppendLine("Created=" & created.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("Failed=" & failed.ToString(CultureInfo.InvariantCulture))
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8)
            Return path
        End Function

        Private Shared Sub AppendViewStudy(sb As StringBuilder, st As CleanViewGeometryStudy)
            Dim v = st.View
            sb.AppendLine("============================================================")
            sb.AppendLine("VIEW " & v.ViewIndex.ToString(CultureInfo.InvariantCulture) & " - " & v.ViewName & " - " & v.RoleCandidate.ToString())
            sb.AppendLine("Sheet=" & v.SheetName &
                          " scale=" & Fmt(v.ScaleFactor) &
                          " rotation=" & Fmt(v.RotationAngle) &
                          " bboxSheet=(" & Fmt(v.SheetMinX) & ";" & Fmt(v.SheetMinY) & ")-(" & Fmt(v.SheetMaxX) & ";" & Fmt(v.SheetMaxY) & ")" &
                          " bboxRaw=(" & Fmt(v.RawMinX) & ";" & Fmt(v.RawMinY) & ")-(" & Fmt(v.RawMaxX) & ";" & Fmt(v.RawMaxY) & ")")
            sb.AppendLine("Geometry: lines H/V/I=" & v.HorizontalLinesCount.ToString(CultureInfo.InvariantCulture) &
                          "/" & v.VerticalLinesCount.ToString(CultureInfo.InvariantCulture) &
                          "/" & v.InclinedLinesCount.ToString(CultureInfo.InvariantCulture) &
                          " circles=" & v.CirclesCount.ToString(CultureInfo.InvariantCulture) &
                          " arcs=" & v.ArcsCount.ToString(CultureInfo.InvariantCulture) &
                          " usable=" & v.UsableGeometryCount.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine("RoleReason=" & v.RoleReason)
            sb.AppendLine()

            sb.AppendLine("[LINES]")
            For Each ln In st.Lines
                sb.AppendLine("idx=" & ln.Index.ToString(CultureInfo.InvariantCulture) &
                              " orientation=" & ln.Orientation &
                              " rawStart=(" & Fmt(ln.RawStartX) & ";" & Fmt(ln.RawStartY) & ")" &
                              " rawEnd=(" & Fmt(ln.RawEndX) & ";" & Fmt(ln.RawEndY) & ")" &
                              " sheetStart=(" & Fmt(ln.SheetStartX) & ";" & Fmt(ln.SheetStartY) & ")" &
                              " sheetEnd=(" & Fmt(ln.SheetEndX) & ";" & Fmt(ln.SheetEndY) & ")" &
                              " lengthRaw=" & Fmt(ln.LengthRaw) &
                              " lengthSheet=" & Fmt(ln.LengthSheet) &
                              " exterior=" & ln.IsExteriorCandidate.ToString() &
                              " role=" & ln.ExteriorRole &
                              " ref=" & ln.ReferenceAvailable.ToString() &
                              " error=" & OneLine(ln.ErrorMessage))
            Next
            sb.AppendLine()

            sb.AppendLine("[CIRCLES]")
            For Each c In st.Circles
                sb.AppendLine("idx=" & c.Index.ToString(CultureInfo.InvariantCulture) &
                              " rawCenter=(" & Fmt(c.RawCenterX) & ";" & Fmt(c.RawCenterY) & ")" &
                              " sheetCenter=(" & Fmt(c.SheetCenterX) & ";" & Fmt(c.SheetCenterY) & ")" &
                              " diameterRaw=" & Fmt(c.DiameterRaw) &
                              " diameterSheet=" & Fmt(c.DiameterSheet) &
                              " row=" & c.RowId.ToString(CultureInfo.InvariantCulture) &
                              " col=" & c.ColumnId.ToString(CultureInfo.InvariantCulture) &
                              " ref=" & c.ReferenceAvailable.ToString() &
                              " error=" & OneLine(c.ErrorMessage))
            Next
            sb.AppendLine()

            sb.AppendLine("[ARCS]")
            For Each a In st.Arcs
                sb.AppendLine("idx=" & a.Index.ToString(CultureInfo.InvariantCulture) &
                              " rawCenter=(" & Fmt(a.RawCenterX) & ";" & Fmt(a.RawCenterY) & ")" &
                              " sheetCenter=(" & Fmt(a.SheetCenterX) & ";" & Fmt(a.SheetCenterY) & ")" &
                              " rawRadius=" & Fmt(a.RawRadius) &
                              " sheetRadius=" & Fmt(a.SheetRadius) &
                              " ref=" & a.ReferenceAvailable.ToString() &
                              " error=" & OneLine(a.ErrorMessage))
            Next
            sb.AppendLine()

            sb.AppendLine("[SLOTS]")
            For Each s In st.Slots
                sb.AppendLine("idx=" & s.Index.ToString(CultureInfo.InvariantCulture) &
                              " rawCenter=(" & Fmt(s.RawCenterX) & ";" & Fmt(s.RawCenterY) & ")" &
                              " sheetCenter=(" & Fmt(s.SheetCenterX) & ";" & Fmt(s.SheetCenterY) & ")" &
                              " rawLengthTotal=" & Fmt(s.RawLengthTotal) &
                              " rawStraightLength=" & Fmt(s.RawStraightLength) &
                              " rawWidth=" & Fmt(s.RawWidth) &
                              " sheetLengthTotal=" & Fmt(s.SheetLengthTotal) &
                              " sheetWidth=" & Fmt(s.SheetWidth) &
                              " row=" & s.RowId.ToString(CultureInfo.InvariantCulture) &
                              " col=" & s.ColumnId.ToString(CultureInfo.InvariantCulture) &
                              " leftArc=" & If(s.LeftArc Is Nothing, "", s.LeftArc.Index.ToString(CultureInfo.InvariantCulture)) &
                              " rightArc=" & If(s.RightArc Is Nothing, "", s.RightArc.Index.ToString(CultureInfo.InvariantCulture)) &
                              " topLine=" & If(s.TopLine Is Nothing, "", s.TopLine.Index.ToString(CultureInfo.InvariantCulture)) &
                              " bottomLine=" & If(s.BottomLine Is Nothing, "", s.BottomLine.Index.ToString(CultureInfo.InvariantCulture)) &
                              " confidence=" & s.Confidence &
                              " error=" & OneLine(s.ErrorMessage))
            Next
            sb.AppendLine()

            sb.AppendLine("[REFERENCES]")
            AppendRef(sb, "LeftRef", st.References.LeftRef)
            AppendRef(sb, "RightRef", st.References.RightRef)
            AppendRef(sb, "TopRef", st.References.TopRef)
            AppendRef(sb, "BottomRef", st.References.BottomRef)
            sb.AppendLine()

            sb.AppendLine("[HOLE_PATTERN]")
            sb.AppendLine("holes=" & st.HolePattern.HoleCount.ToString(CultureInfo.InvariantCulture) &
                          " rows=" & st.HolePattern.RowCount.ToString(CultureInfo.InvariantCulture) &
                          " columns=" & st.HolePattern.ColumnCount.ToString(CultureInfo.InvariantCulture) &
                          " diameterGroups=" & st.HolePattern.DiameterGroupCount.ToString(CultureInfo.InvariantCulture) &
                          " symmetryX=" & st.HolePattern.SymmetryX.ToString() &
                          " symmetryY=" & st.HolePattern.SymmetryY.ToString())
            sb.AppendLine(st.HolePattern.Summary)
            sb.AppendLine()

            sb.AppendLine("[CANDIDATE_DIMENSIONS]")
            For Each d In st.Candidates
                sb.AppendLine(d.Name &
                              " type=" & d.Kind.ToString() &
                              " expected=" & Fmt(d.ExpectedValue) &
                              " from=" & d.FromRole &
                              " to=" & d.ToRole &
                              " rawFrom=(" & Fmt(d.RawFromX) & ";" & Fmt(d.RawFromY) & ")" &
                              " rawTo=(" & Fmt(d.RawToX) & ";" & Fmt(d.RawToY) & ")" &
                              " sheetFrom=(" & Fmt(d.SheetFromX) & ";" & Fmt(d.SheetFromY) & ")" &
                              " sheetTo=(" & Fmt(d.SheetToX) & ";" & Fmt(d.SheetToY) & ")" &
                              " method=" & d.PreferredMethod &
                              " fallback=" & d.FallbackMethod &
                              " side=" & d.Side &
                              " lane=" & d.LaneLevel.ToString(CultureInfo.InvariantCulture) &
                              " placement=" & OneLine(d.PlacementReason) &
                              " risk=" & d.Risk)
            Next
            sb.AppendLine()

            sb.AppendLine("[WARNINGS]")
            For Each w In st.Warnings
                sb.AppendLine(w)
            Next
            sb.AppendLine()
        End Sub

        Private Shared Sub AppendRef(sb As StringBuilder, name As String, ln As CleanLineStudy)
            If ln Is Nothing Then
                sb.AppendLine(name & " missing=True")
                Return
            End If
            sb.AppendLine(name &
                          " lineIdx=" & ln.Index.ToString(CultureInfo.InvariantCulture) &
                          " orientation=" & ln.Orientation &
                          " rawMid=(" & Fmt((ln.RawStartX + ln.RawEndX) / 2.0R) & ";" & Fmt((ln.RawStartY + ln.RawEndY) / 2.0R) & ")" &
                          " sheetMid=(" & Fmt((ln.SheetStartX + ln.SheetEndX) / 2.0R) & ";" & Fmt((ln.SheetStartY + ln.SheetEndY) / 2.0R) & ")" &
                          " ref=" & ln.ReferenceAvailable.ToString())
        End Sub

        Private Shared Sub SafeLog(log As Action(Of String), line As String)
            Try
                If log IsNot Nothing Then log(line)
            Catch
            End Try
        End Sub

        Private Shared Function Fmt(value As Double) As String
            Return value.ToString("0.############", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function OneLine(value As String) As String
            Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
        End Function
    End Class

End Namespace
