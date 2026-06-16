Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports IOPath = System.IO.Path
Imports System.Runtime.InteropServices
Imports SolidEdgeAssembly
Imports SolidEdgeDraft
Imports SolidEdgeFramework
Imports SolidEdgeFrameworkSupport
Imports SolidEdgePart

''' <summary>Plano de corte láser 1:1 agrupado por espesor (módulo aislado del motor DFT individual).</summary>
Public Class LaserCutSheetService
    Public Const LaserStartX As Double = 0.02
    Public Const LaserStartY As Double = 0.02
    Public Const LaserPieceGapX As Double = 0.05
    Public Const LaserRowGapY As Double = 0.2
    ''' <summary>Espacio reservado a la izquierda para la etiqueta de espesor en cada fila (m).</summary>
    Public Const LaserThicknessLabelWidth As Double = 0.12
    ''' <summary>Escala del texto de etiquetas en el plano (1 = tamaño plantilla; 5 ≈ cinco veces mayor).</summary>
    Public Const LaserLabelTextScale As Double = 5.0
    ''' <summary>Separación vertical entre vista y texto de pieza (m), proporcional a <see cref="LaserLabelTextScale"/>.</summary>
    Private Const LaserLabelGapBelowViewBase As Double = 0.012
    Private Const LaserTextCharWidthBase As Double = 0.00125
    Private Const LaserTextLineHeightBase As Double = 0.0045
    Private Const LaserTextMinWidth As Double = 0.12

    Private Const ScaleOne As Double = 1.0
    Private Const LaserDftFileName As String = "Piezas a pedir de Corte"
    Public Const LaserOutputSubfolder As String = "Corte Laser"
    Private Const LaserPiezas3dSubfolder As String = "piezas 3d"
    Private Const LaserPlanosDftSubfolder As String = "planos DFT"
    Private Const BendListFileName As String = "Piezas a plegar.txt"

    Private ReadOnly _logger As Logger
    Private _laserFileLog As StreamWriter = Nothing

    Public Sub New(logger As Logger)
        _logger = logger
    End Sub

    Public Sub LogLaser(msg As String)
        If _logger IsNot Nothing Then _logger.Log(msg)
        Try
            If _laserFileLog IsNot Nothing Then
                _laserFileLog.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) & " " & msg)
                _laserFileLog.Flush()
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Usa <see cref="AssemblyComponentService"/> (mismo recorrido que la columna de componentes). Sin lectura COM por pieza.</summary>
    Public Function ScanAssembly(asmPath As String,
                               outputFolder As String,
                               templateDxfPath As String,
                               showSolidEdge As Boolean) As List(Of LaserCutPieceInfo)
        LogLaser("[LASER][ENTER]")
        LogLaser("[LASER][ASM][SCAN_START] path=" & asmPath)
        If String.IsNullOrWhiteSpace(asmPath) OrElse Not File.Exists(asmPath) Then Return New List(Of LaserCutPieceInfo)()

        Dim items = AssemblyComponentService.LoadAssemblyComponentItems(
            asmPath,
            uniqueOnly:=True,
            showSolidEdge,
            _logger,
            Sub(phase As String, current As Integer, total As Integer)
                LogLaser("[LASER][ASM][PROGRESS] " & phase & " n=" & current.ToString(CultureInfo.InvariantCulture))
            End Sub)
        LogLaser("[LASER][ASM][SCAN] componentes=" & items.Count.ToString(CultureInfo.InvariantCulture))
        Return BuildPieceListFromComponentItems(items, outputFolder, flatByPath:=Nothing)
    End Function

    ''' <summary>Tabla láser desde lista ASM ya cargada (no abre Solid Edge).</summary>
    Public Function BuildPieceListFromComponentItems(items As IEnumerable(Of AssemblyComponentItem),
                                                       outputFolder As String,
                                                       flatByPath As Dictionary(Of String, Boolean?)) As List(Of LaserCutPieceInfo)
        Dim pieces As New Dictionary(Of String, LaserCutPieceInfo)(StringComparer.OrdinalIgnoreCase)
        If items Is Nothing Then Return New List(Of LaserCutPieceInfo)()

        For Each it In items
            If it Is Nothing OrElse String.IsNullOrWhiteSpace(it.FullPath) Then Continue For
            If String.Equals(it.Kind, "ASM", StringComparison.OrdinalIgnoreCase) Then Continue For
            If Not String.Equals(it.Kind, "PAR", StringComparison.OrdinalIgnoreCase) AndAlso
               Not String.Equals(it.Kind, "PSM", StringComparison.OrdinalIgnoreCase) Then Continue For

            Dim fullPath As String = it.FullPath.Trim()
            If LaserCutPartFilters.ShouldExcludeFile(fullPath) Then
                LogLaser("[LASER][FILTER][EXCLUDE] file=" & IOPath.GetFileName(fullPath))
                Continue For
            End If
            LogLaser("[LASER][FILTER][INCLUDE] file=" & IOPath.GetFileName(fullPath))

            If pieces.ContainsKey(fullPath) Then
                pieces(fullPath).Quantity += Math.Max(1, it.OccurrenceCount)
                LogLaser("[LASER][QTY][MERGE] file=" & IOPath.GetFileName(fullPath) &
                         " qty=" & pieces(fullPath).Quantity.ToString(CultureInfo.InvariantCulture))
                Continue For
            End If

            Dim isPsm As Boolean = String.Equals(it.Kind, "PSM", StringComparison.OrdinalIgnoreCase)
            Dim qty As Integer = Math.Max(1, it.OccurrenceCount)
            Dim info As New LaserCutPieceInfo With {
                .Include = True,
                .FilePath = fullPath,
                .FileName = IOPath.GetFileName(fullPath),
                .FileNameNoExt = IOPath.GetFileNameWithoutExtension(fullPath),
                .FileType = If(isPsm, "PSM", "PAR"),
                .Quantity = qty,
                .IsSheetMetal = isPsm,
                .Status = "Falta espesor",
                .Notes = "Indique espesor en la tabla (mm)"
            }

            If isPsm Then
                info.IsBent = Nothing
                If flatByPath IsNot Nothing AndAlso flatByPath.ContainsKey(fullPath) Then
                    info.HasFlatPattern = flatByPath(fullPath)
                    If info.HasFlatPattern.HasValue AndAlso Not info.HasFlatPattern.Value Then
                        info.Status = "SIN FLAT"
                        info.Notes = "Sin desarrollo flat"
                    End If
                    LogLaser("[LASER][PSM][FLAT] file=" & info.FileName & " hasFlat=" & info.HasFlatPattern.ToString())
                Else
                    info.HasFlatPattern = Nothing
                End If
            Else
                info.HasFlatPattern = Nothing
                info.IsBent = Nothing
            End If

            If Not String.IsNullOrWhiteSpace(outputFolder) Then
                Dim cfg As New JobConfiguration With {.OutputFolder = outputFolder}
                info.SourceDftPath = DraftStandaloneMotorPaths.GetExpectedStandaloneDraftPath(cfg, fullPath)
            End If

            pieces(fullPath) = info
            LogLaser("[LASER][QTY] file=" & info.FileName & " occurrences=" & qty.ToString(CultureInfo.InvariantCulture))
        Next

        Dim list = pieces.Values.OrderBy(Function(p) p.ThicknessMm.GetValueOrDefault(Double.MaxValue)).
            ThenBy(Function(p) p.FileNameNoExt, StringComparer.OrdinalIgnoreCase).ToList()
        WriteSummaryLogs(list)
        LogLaser("[LASER][UI][TABLE_LOAD] count=" & list.Count.ToString(CultureInfo.InvariantCulture))
        Return list
    End Function

    ''' <summary>Tornillería y elementos comerciales del ASM (piezas excluidas del plano láser).</summary>
    Public Function BuildHardwareListFromComponentItems(items As IEnumerable(Of AssemblyComponentItem)) As List(Of AssemblyHardwareItem)
        Dim hardware As New Dictionary(Of String, AssemblyHardwareItem)(StringComparer.OrdinalIgnoreCase)
        If items Is Nothing Then Return New List(Of AssemblyHardwareItem)()

        For Each it In items
            If it Is Nothing OrElse String.IsNullOrWhiteSpace(it.FullPath) Then Continue For
            If String.Equals(it.Kind, "ASM", StringComparison.OrdinalIgnoreCase) Then Continue For

            Dim fullPath As String = it.FullPath.Trim()
            Dim category As String = LaserCutPartFilters.ClassifyHardwareCategory(fullPath)
            If category Is Nothing Then Continue For

            If hardware.ContainsKey(fullPath) Then
                hardware(fullPath).Quantity += Math.Max(1, it.OccurrenceCount)
                LogLaser("[LASER][HARDWARE][QTY][MERGE] file=" & IOPath.GetFileName(fullPath) &
                         " qty=" & hardware(fullPath).Quantity.ToString(CultureInfo.InvariantCulture))
                Continue For
            End If

            Dim spec As String = LaserCutPartFilters.TryParseSizeSpec(fullPath)
            Dim info As New AssemblyHardwareItem With {
                .Category = category,
                .FilePath = fullPath,
                .FileName = IOPath.GetFileName(fullPath),
                .FileNameNoExt = IOPath.GetFileNameWithoutExtension(fullPath),
                .Kind = If(it.Kind, ""),
                .Quantity = Math.Max(1, it.OccurrenceCount),
                .SizeSpec = spec,
                .Notes = If(String.IsNullOrWhiteSpace(spec), "", "Especificación desde nombre de fichero")
            }
            hardware(fullPath) = info
            LogLaser("[LASER][HARDWARE][INCLUDE] cat=" & category & " file=" & info.FileName &
                     " qty=" & info.Quantity.ToString(CultureInfo.InvariantCulture) &
                     If(String.IsNullOrWhiteSpace(spec), "", " spec=" & spec))
        Next

        Dim list = hardware.Values.OrderBy(Function(h) h.Category, StringComparer.OrdinalIgnoreCase).
            ThenBy(Function(h) h.FileNameNoExt, StringComparer.OrdinalIgnoreCase).ToList()
        LogLaser("[LASER][HARDWARE][SUMMARY] refs=" & list.Count.ToString(CultureInfo.InvariantCulture) &
                 " totalQty=" & list.Sum(Function(h) Math.Max(1, h.Quantity)).ToString(CultureInfo.InvariantCulture))
        Return list
    End Function

    ''' <summary>Espesor rápido en escaneo: solo DFT ya generados (no abre PAR/PSM).</summary>
    Public Sub FillThicknessesFromExistingDraftsOnly(pieces As IList(Of LaserCutPieceInfo),
                                                     outputFolder As String,
                                                     showSolidEdge As Boolean,
                                                     Optional progress As Action(Of Integer, Integer, String) = Nothing)
        If pieces Is Nothing OrElse pieces.Count = 0 Then Return
        Dim total As Integer = pieces.Count
        Dim index As Integer = 0
        For Each p In pieces
            index += 1
            If p Is Nothing Then Continue For
            progress?.Invoke(index, total, p.FileName)
            Dim needThickness As Boolean = Not p.ThicknessMm.HasValue OrElse p.ThicknessMm.Value <= 0
            Dim needMaterial As Boolean = String.IsNullOrWhiteSpace(p.Material)
            If Not needThickness AndAlso Not needMaterial Then Continue For

            Dim dftPath As String = ResolveExistingPieceDraftPath(p, outputFolder)
            If String.IsNullOrWhiteSpace(dftPath) Then Continue For
            Try
                Dim mdDft As DrawingMetadataInput = Nothing
                If DrawingMetadataService.TryLoadMetadataFromDraftPath(dftPath, showSolidEdge, _logger, mdDft) AndAlso mdDft IsNot Nothing Then
                    ApplyThicknessFromMetadata(p, mdDft.Espesor, If(mdDft.EspesorSource, "DFT"))
                    ApplyMaterialFromMetadata(p, mdDft.Material, If(mdDft.MaterialSource, "DFT"))
                End If
            Catch ex As Exception
                If _logger IsNot Nothing Then _logger.LogException("FillThickness dft " & p.FileName, ex)
            End Try
        Next
    End Sub

    ''' <summary>Espesor desde DFT y, si falta, abriendo PAR/PSM (lento; usar solo bajo demanda).</summary>
    Public Sub FillThicknessesFromDraftsAndModels(pieces As IList(Of LaserCutPieceInfo), showSolidEdge As Boolean)
        If pieces Is Nothing OrElse pieces.Count = 0 Then Return
        For Each p In pieces
            If p Is Nothing Then Continue For
            If p.ThicknessMm.HasValue AndAlso p.ThicknessMm.Value > 0 Then Continue For

            Dim outRoot As String = ""
            If Not String.IsNullOrWhiteSpace(p.SourceDftPath) Then
                Try
                    outRoot = IOPath.GetDirectoryName(IOPath.GetDirectoryName(p.SourceDftPath))
                Catch
                    outRoot = ""
                End Try
            End If
            Dim dftPath As String = ResolveExistingPieceDraftPath(p, outRoot)
            If Not String.IsNullOrWhiteSpace(dftPath) AndAlso File.Exists(dftPath) Then
                Try
                    Dim mdDft As DrawingMetadataInput = Nothing
                    If DrawingMetadataService.TryLoadMetadataFromDraftPath(dftPath, showSolidEdge, _logger, mdDft) AndAlso mdDft IsNot Nothing Then
                        ApplyThicknessFromMetadata(p, mdDft.Espesor, If(mdDft.EspesorSource, "DFT"))
                        ApplyMaterialFromMetadata(p, mdDft.Material, If(mdDft.MaterialSource, "DFT"))
                    End If
                Catch ex As Exception
                    If _logger IsNot Nothing Then _logger.LogException("FillThickness dft " & p.FileName, ex)
                End Try
            End If

            If p.ThicknessMm.HasValue AndAlso p.ThicknessMm.Value > 0 AndAlso Not String.IsNullOrWhiteSpace(p.Material) Then Continue For
            Try
                Dim md As DrawingMetadataInput = Nothing
                If DrawingMetadataService.TryLoadMetadataFromModelFile(p.FilePath, showSolidEdge, _logger, md) AndAlso md IsNot Nothing Then
                    ApplyThicknessFromMetadata(p, md.Espesor, If(md.EspesorSource, "modelo"))
                    ApplyMaterialFromMetadata(p, md.Material, If(md.MaterialSource, "modelo"))
                End If
            Catch ex As Exception
                If _logger IsNot Nothing Then _logger.LogException("FillThickness model " & p.FileName, ex)
            End Try
        Next
    End Sub

    Private Sub ApplyMaterialFromMetadata(piece As LaserCutPieceInfo, materialText As String, source As String)
        If piece Is Nothing OrElse String.IsNullOrWhiteSpace(materialText) Then Return
        If Not String.IsNullOrWhiteSpace(piece.Material) Then Return
        piece.Material = materialText.Trim()
        LogLaser("[LASER][MATERIAL][" & source & "] file=" & piece.FileName & " mat=" & piece.Material)
    End Sub

    Private Sub ApplyThicknessFromMetadata(piece As LaserCutPieceInfo, thicknessText As String, source As String)
        If piece Is Nothing OrElse String.IsNullOrWhiteSpace(thicknessText) Then Return
        Dim parsed = TryParseThicknessMm(thicknessText)
        If parsed.HasValue AndAlso parsed.Value > 0 Then
            piece.ThicknessMm = parsed
            piece.ThicknessText = parsed.Value.ToString("0.###", CultureInfo.InvariantCulture)
            If String.Equals(piece.Status, "Falta espesor", StringComparison.OrdinalIgnoreCase) Then piece.Status = "Listo"
            LogLaser("[LASER][THICKNESS][" & source & "] file=" & piece.FileName &
                     " mm=" & parsed.Value.ToString("0.###", CultureInfo.InvariantCulture))
        ElseIf String.IsNullOrWhiteSpace(piece.ThicknessText) Then
            piece.ThicknessText = thicknessText.Trim()
            LogLaser("[LASER][THICKNESS][" & source & "][RAW] file=" & piece.FileName & " text=" & thicknessText.Trim())
        End If
    End Sub

    Public Function GenerateLaserCutSheet(app As Application,
                                          pieces As IList(Of LaserCutPieceInfo),
                                          outputFolder As String,
                                          templateDxfPath As String,
                                          showSolidEdge As Boolean,
                                          Optional sourceAsmPath As String = Nothing,
                                          Optional asmComponents As IEnumerable(Of AssemblyComponentItem) = Nothing) As LaserCutGenerateResult
        Dim result As New LaserCutGenerateResult()
        LogLaser("[LASER][DFT][CREATE]")
        If app Is Nothing Then
            result.ErrorMessage = "Solid Edge no conectado."
            Return result
        End If
        If String.IsNullOrWhiteSpace(templateDxfPath) OrElse Not File.Exists(templateDxfPath) Then
            result.ErrorMessage = "Template DXF_LIMPIO no encontrado: " & templateDxfPath
            Return result
        End If

        Dim included = pieces.Where(Function(p) p IsNot Nothing AndAlso p.Include).ToList()
        If included.Count = 0 Then
            result.ErrorMessage = "No hay piezas incluidas."
            Return result
        End If

        Dim outDir As String = IOPath.Combine(outputFolder.Trim(), LaserOutputSubfolder)
        Directory.CreateDirectory(outDir)
        Dim laserLogPath As String = IOPath.Combine(outDir, "laser_cut_" & DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".txt")
        Try
            _laserFileLog = New StreamWriter(laserLogPath, append:=False, encoding:=System.Text.Encoding.UTF8)
            _laserFileLog.WriteLine("=== laser_cut " & DateTime.Now.ToString("o", CultureInfo.InvariantCulture) & " ===")
        Catch
            _laserFileLog = Nothing
        End Try
        result.LaserLogPath = laserLogPath

        Dim dftPath As String = IOPath.Combine(outDir, LaserDftFileName & ".dft")
        Dim dxfPath As String = IOPath.Combine(outDir, LaserDftFileName & ".dxf")
        Dim draftDoc As DraftDocument = Nothing
        Dim dftSaved As Boolean = False

        Try
            app.Visible = showSolidEdge
            app.DisplayAlerts = False
            draftDoc = CType(app.Documents.Add("SolidEdge.DraftDocument", templateDxfPath), DraftDocument)
            DoIdle(app)
            Dim sheet As Sheet = draftDoc.ActiveSheet
            Dim viewsBefore As Integer = 0
            Try : viewsBefore = sheet.DrawingViews.Count : Catch : End Try
            LogLaser("[LASER][DFT][VIEWS_BEFORE] count=" & viewsBefore.ToString(CultureInfo.InvariantCulture))

            Dim groups = included.
                GroupBy(Function(p) p.ThicknessMm.GetValueOrDefault(0)).
                OrderBy(Function(g) g.Key).
                ToList()

            Dim rowTopY As Double = LaserStartY
            LogLaser("[LASER][COORD] row advance: nextRowTop = currentRowTop - maxRowHeight - LaserRowGapY (Y decrece hacia abajo en hoja)")

            For Each grp In groups
                Dim thicknessKey As Double = grp.Key
                LogLaser("[LASER][ROW][START] espesor=" & thicknessKey.ToString("0.###", CultureInfo.InvariantCulture))
                Dim rowLeftX As Double = LaserStartX + LaserThicknessLabelWidth
                Dim rowNextX As Double = rowLeftX
                Dim rowMaxHeight As Double = 0

                InsertSheetText(sheet, LaserStartX, rowTopY,
                                "Espesor " & thicknessKey.ToString("0.###", CultureInfo.InvariantCulture) & " mm",
                                LaserLabelTextScale)

                For Each piece In grp.OrderBy(Function(p) p.FileNameNoExt, StringComparer.OrdinalIgnoreCase)
                    Dim useFlat As Boolean = True
                    If piece.IsSheetMetal AndAlso piece.HasFlatPattern.HasValue AndAlso Not piece.HasFlatPattern.Value Then
                        useFlat = False
                        piece.PlacedViewMode = "Principal 1:1"
                        LogLaser("[LASER][NO_FLAT] file=" & piece.FileName & " -> vista principal 1:1 (mayor Range, como DFT)")
                        piece.Notes = "Sin flat: vista principal 1:1"
                    ElseIf piece.IsSheetMetal AndAlso Not piece.HasFlatPattern.HasValue Then
                        ' Sin dato de flat: intentar flat primero; InsertLaserCutPieceView hace fallback a principal.
                        LogLaser("[LASER][FLAT][UNKNOWN] file=" & piece.FileName & " -> flat, con fallback a principal")
                    End If

                    Dim dv As DrawingView = Nothing
                    Try
                        LogLaser("[LASER][VIEW][TRY] name=" & piece.FileNameNoExt & " path=" & piece.FilePath &
                                 " mode=" & If(useFlat, "flat", "principal"))
                        dv = CojonudoBestFit_Bueno.InsertLaserCutPieceView(
                            app, draftDoc, sheet, piece.FilePath, templateDxfPath,
                            0.15, 0.2, ScaleOne, useFlat, AddressOf LogLaser)
                        If dv Is Nothing Then
                            LogLaser("[LASER][VIEW][FAIL] name=" & piece.FileNameNoExt)
                            piece.Status = "Error vista"
                            piece.PlacedViewMode = ""
                            piece.Notes = "No se pudo insertar vista 1:1"
                            Continue For
                        End If

                        If String.IsNullOrWhiteSpace(piece.PlacedViewMode) Then
                            piece.PlacedViewMode = If(useFlat, "Flat 1:1", "Principal 1:1")
                        End If

                        MoveViewTopLeft(app, dv, rowNextX, rowTopY)
                        SafeUpdateView(dv)
                        DoIdle(app)

                        Dim xmin As Double, ymin As Double, xmax As Double, ymax As Double
                        If Not CojonudoBestFit_Bueno.TryGetViewRangePublic(dv, xmin, ymin, xmax, ymax) Then
                            LogLaser("[LASER][VIEW][FAIL] no range after move name=" & piece.FileNameNoExt)
                            piece.Status = "Sin range"
                            Continue For
                        End If
                        Dim w As Double = Math.Abs(xmax - xmin)
                        Dim h As Double = Math.Abs(ymax - ymin)
                        LogLaser("[LASER][VIEW][RANGE] name=" & piece.FileNameNoExt &
                                 " x1=" & xmin.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " y1=" & ymin.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " x2=" & xmax.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " y2=" & ymax.ToString("0.0000", CultureInfo.InvariantCulture))
                        LogLaser("[LASER][ROW][PIECE] name=" & piece.FileNameNoExt &
                                 " x=" & rowNextX.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " y=" & rowTopY.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " rangeW=" & w.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " rangeH=" & h.ToString("0.0000", CultureInfo.InvariantCulture))

                        Dim labelGapY As Double = LaserLabelGapBelowViewBase * LaserLabelTextScale
                        Dim labelText As String = FormatLaserPieceLabel(piece)
                        Dim labelLineCount As Integer = Math.Max(1, labelText.Split(New String() {System.Environment.NewLine}, StringSplitOptions.None).Length)
                        Dim labelWidth As Double = EstimateLaserLabelWidth(labelText, LaserLabelTextScale, w)
                        Dim centerX As Double = (Math.Min(xmin, xmax) + Math.Max(xmin, xmax)) / 2.0
                        Dim labelLeft As Double = centerX - (labelWidth / 2.0R)
                        If labelLeft < rowNextX Then
                            Dim shiftX As Double = rowNextX - labelLeft
                            MoveViewTopLeft(app, dv, Math.Min(xmin, xmax) + shiftX, rowTopY)
                            SafeUpdateView(dv)
                            DoIdle(app)
                            If CojonudoBestFit_Bueno.TryGetViewRangePublic(dv, xmin, ymin, xmax, ymax) Then
                                w = Math.Abs(xmax - xmin)
                                h = Math.Abs(ymax - ymin)
                                centerX = (Math.Min(xmin, xmax) + Math.Max(xmin, xmax)) / 2.0
                                labelLeft = centerX - (labelWidth / 2.0R)
                                LogLaser("[LASER][TEXT][SHIFT_VIEW] name=" & piece.FileNameNoExt &
                                         " shiftX=" & shiftX.ToString("0.0000", CultureInfo.InvariantCulture))
                            End If
                        End If

                        Dim labelY As Double = Math.Min(ymin, ymax) - labelGapY
                        Dim labelBlockHeight As Double = EstimateLaserLabelHeight(labelLineCount, LaserLabelTextScale)
                        Dim labelRight As Double = labelLeft + labelWidth
                        Dim labelBottomY As Double = labelY - labelBlockHeight
                        InsertCenteredSheetText(sheet, centerX, labelY, labelText, labelWidth, LaserLabelTextScale)
                        LogLaser("[LASER][TEXT][NAME] width=" & labelWidth.ToString("0.0000", CultureInfo.InvariantCulture) &
                                 " lines=" & labelLineCount.ToString(CultureInfo.InvariantCulture) &
                                 " text=" & labelText.Replace(System.Environment.NewLine, " | "))

                        rowMaxHeight = Math.Max(rowMaxHeight, Math.Abs(rowTopY - labelBottomY))

                        rowNextX = Math.Max(Math.Max(xmin, xmax), labelRight) + LaserPieceGapX
                        piece.Status = "Colocada"
                        LogLaser("[LASER][VIEW][ADD] name=" & piece.FileNameNoExt)
                    Catch ex As Exception
                        piece.Status = "Error"
                        piece.Notes = ex.Message
                        If _logger IsNot Nothing Then _logger.LogException("LaserCut place piece", ex)
                    End Try
                Next

                ' Siguiente fila: altura máxima de la fila anterior + 20 cm (LaserRowGapY = 0,20 m).
                Dim nextY As Double = rowTopY - rowMaxHeight - LaserRowGapY
                LogLaser("[LASER][ROW][END] espesor=" & thicknessKey.ToString("0.###", CultureInfo.InvariantCulture) &
                         " maxHeight=" & rowMaxHeight.ToString("0.0000", CultureInfo.InvariantCulture) &
                         " nextY=" & nextY.ToString("0.0000", CultureInfo.InvariantCulture))
                rowTopY = nextY
            Next

            WriteSummaryLogs(included)

            Dim viewsAfter As Integer = 0
            Try : viewsAfter = sheet.DrawingViews.Count : Catch : End Try
            LogLaser("[LASER][DFT][VIEWS_AFTER] count=" & viewsAfter.ToString(CultureInfo.InvariantCulture))

            SaveDraftDocumentSafe(draftDoc, dftPath, "DFT")
            dftSaved = True
            LogLaser("[LASER][DFT][SAVE] path=" & dftPath)
            result.DftPath = dftPath

            LogLaser("[LASER][DXF][EXPORT]")
            Try
                Dim hiddenForDxf = HideDottedAndBendLinesForLaserDxf(draftDoc)
                LogLaser("[LASER][DXF][CLEAN_DOTTED] hidden=" & hiddenForDxf.ToString(CultureInfo.InvariantCulture))
                SaveDraftCopySafe(draftDoc, dxfPath, "DXF")
                LogLaser("[LASER][DXF][OK] path=" & dxfPath)
                result.DxfPath = dxfPath
            Catch exDxf As Exception
                LogLaser("[LASER][DXF][WARN] " & exDxf.Message)
                If _logger IsNot Nothing Then _logger.LogException("LaserCut DXF export", exDxf)
            End Try

            result.BendListPath = SaveBendList(outDir, included)
            CopyIncludedPieceAssetsToLaserFolders(outDir, outputFolder.Trim(), included)
            result.ExcelListPath = LaserCutPieceListExport.SaveExcelCompatibleList(
                outDir, included, sourceAsmPath, AddressOf LogLaser)
            If asmComponents IsNot Nothing Then
                Dim hardware = BuildHardwareListFromComponentItems(asmComponents)
                If hardware.Count > 0 Then
                    result.HardwareListPath = AssemblyHardwareListExport.SaveExcelCompatibleList(
                        outDir, hardware, sourceAsmPath, AddressOf LogLaser)
                End If
            End If
            result.Success = True
        Catch ex As Exception
            result.ErrorMessage = "Error al generar el plano de corte láser: " & ex.Message
            If ex.InnerException IsNot Nothing Then
                result.ErrorMessage &= " (" & ex.InnerException.Message & ")"
            End If
            If _logger IsNot Nothing Then _logger.LogException("GenerateLaserCutSheet", ex)
        Finally
            Try
                If draftDoc IsNot Nothing Then draftDoc.Close(Not dftSaved)
            Catch
            End Try
            Try
                If _laserFileLog IsNot Nothing Then
                    _laserFileLog.Dispose()
                    _laserFileLog = Nothing
                End If
            Catch
            End Try
            LogLaser("[LASER][EXIT]")
        End Try

        Return result
    End Function

    ''' <summary>Copia modelos 3D (PAR/PSM) y planos DFT individuales de las piezas incluidas en el plano láser.</summary>
    Private Sub CopyIncludedPieceAssetsToLaserFolders(laserOutDir As String,
                                                        outputFolder As String,
                                                        pieces As IList(Of LaserCutPieceInfo))
        If String.IsNullOrWhiteSpace(laserOutDir) OrElse pieces Is Nothing Then Return

        Dim dir3d As String = IOPath.Combine(laserOutDir, LaserPiezas3dSubfolder)
        Dim dirDft As String = IOPath.Combine(laserOutDir, LaserPlanosDftSubfolder)
        Directory.CreateDirectory(dir3d)
        Directory.CreateDirectory(dirDft)

        Dim copied3d As Integer = 0
        Dim skipped3d As Integer = 0
        Dim copiedDft As Integer = 0
        Dim skippedDft As Integer = 0

        For Each p In pieces
            If p Is Nothing OrElse Not p.Include Then Continue For

            If Not String.IsNullOrWhiteSpace(p.FilePath) AndAlso File.Exists(p.FilePath) Then
                Dim ext As String = IOPath.GetExtension(p.FilePath).ToLowerInvariant()
                If ext = ".par" OrElse ext = ".psm" Then
                    If TryCopyAssetFile(p.FilePath, dir3d, "[LASER][COPY][3D]") Then
                        copied3d += 1
                    Else
                        skipped3d += 1
                    End If
                End If
            Else
                LogLaser("[LASER][COPY][3D][SKIP] modelo no encontrado file=" & If(p.FileName, ""))
                skipped3d += 1
            End If

            Dim srcDft As String = ResolveExistingPieceDraftPath(p, outputFolder)
            If String.IsNullOrWhiteSpace(srcDft) Then
                LogLaser("[LASER][COPY][DFT][SKIP] no encontrado file=" & If(p.FileName, ""))
                skippedDft += 1
            ElseIf TryCopyAssetFile(srcDft, dirDft, "[LASER][COPY][DFT]") Then
                copiedDft += 1
            Else
                skippedDft += 1
            End If
        Next

        LogLaser("[LASER][COPY][3D][SUMMARY] copied=" & copied3d.ToString(CultureInfo.InvariantCulture) &
                 " skipped=" & skipped3d.ToString(CultureInfo.InvariantCulture) & " dir=" & dir3d)
        LogLaser("[LASER][COPY][DFT][SUMMARY] copied=" & copiedDft.ToString(CultureInfo.InvariantCulture) &
                 " skipped=" & skippedDft.ToString(CultureInfo.InvariantCulture) & " dir=" & dirDft)
    End Sub

    Private Function TryCopyAssetFile(src As String, destDir As String, logPrefix As String) As Boolean
        If String.IsNullOrWhiteSpace(src) OrElse Not File.Exists(src) OrElse String.IsNullOrWhiteSpace(destDir) Then Return False
        Dim dest As String = IOPath.Combine(destDir, IOPath.GetFileName(src))
        Try
            If String.Equals(IOPath.GetFullPath(src), IOPath.GetFullPath(dest), StringComparison.OrdinalIgnoreCase) Then
                LogLaser(logPrefix & "[SKIP] mismo archivo " & IOPath.GetFileName(src))
                Return False
            End If
            File.Copy(src, dest, overwrite:=True)
            LogLaser(logPrefix & " " & src & " -> " & dest)
            Return True
        Catch ex As Exception
            LogLaser(logPrefix & "[FAIL] " & IOPath.GetFileName(src) & " " & ex.Message)
            If _logger IsNot Nothing Then _logger.LogException("TryCopyAssetFile", ex)
            Return False
        End Try
    End Function

    ''' <summary>Localiza el DFT generado bajo OutputFolder\DFT (incluye sufijos _001 y DIMLAB).</summary>
    Private Shared Function ResolveExistingPieceDraftPath(piece As LaserCutPieceInfo, outputFolder As String) As String
        If piece Is Nothing Then Return ""
        If Not String.IsNullOrWhiteSpace(piece.SourceDftPath) AndAlso File.Exists(piece.SourceDftPath) Then
            Return IOPath.GetFullPath(piece.SourceDftPath)
        End If
        If String.IsNullOrWhiteSpace(outputFolder) OrElse String.IsNullOrWhiteSpace(piece.FilePath) Then Return ""

        Dim dftDir As String = IOPath.Combine(outputFolder.Trim().TrimEnd(
            IOPath.DirectorySeparatorChar, IOPath.AltDirectorySeparatorChar), "DFT")
        If Not Directory.Exists(dftDir) Then Return ""

        Dim baseStem As String = IOPath.GetFileNameWithoutExtension(piece.FilePath)
        Dim directNames As String() = {
            baseStem & ".dft",
            baseStem & "_DIMLAB_REF_TEST.dft"
        }
        For Each name In directNames
            Dim candidate As String = IOPath.Combine(dftDir, name)
            If File.Exists(candidate) Then Return IOPath.GetFullPath(candidate)
        Next

        Dim numbered = Directory.GetFiles(dftDir, baseStem & "_*.dft", SearchOption.TopDirectoryOnly).
            OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).
            ToList()
        If numbered.Count > 0 Then Return numbered(0)

        Dim anyMatch = Directory.GetFiles(dftDir, baseStem & "*.dft", SearchOption.TopDirectoryOnly).
            OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).
            ToList()
        If anyMatch.Count > 0 Then Return anyMatch(0)

        Return ""
    End Function

    Private Shared Function FormatLaserPieceLabel(piece As LaserCutPieceInfo) As String
        If piece Is Nothing Then Return ""
        Dim qty As Integer = Math.Max(1, piece.Quantity)
        Dim thickTxt As String = "?"
        If piece.ThicknessMm.HasValue AndAlso piece.ThicknessMm.Value > 0 Then
            thickTxt = piece.ThicknessMm.Value.ToString("0.###", CultureInfo.InvariantCulture) & " mm"
        ElseIf Not String.IsNullOrWhiteSpace(piece.ThicknessText) Then
            thickTxt = piece.ThicknessText.Trim()
        End If
        Dim matTxt As String = If(String.IsNullOrWhiteSpace(piece.Material), "—", piece.Material.Trim())
        Dim line1 As String = If(piece.FileNameNoExt, "").Trim()
        Dim line2 As String = "Esp. " & thickTxt & "  |  " &
                              qty.ToString(CultureInfo.InvariantCulture) & " ud.  |  " & matTxt
        If piece.IsSheetMetal AndAlso piece.IsBent.GetValueOrDefault(False) Then
            line2 &= "  |  LLEVA PLIEGUE"
        End If
        Return line1 & System.Environment.NewLine & line2
    End Function

    Private Shared Function EstimateLaserLabelWidth(text As String, textScale As Double, viewWidth As Double) As Double
        Dim maxChars As Integer = 0
        For Each line In If(text, "").Split(New String() {System.Environment.NewLine}, StringSplitOptions.None)
            maxChars = Math.Max(maxChars, If(line, "").Length)
        Next
        Dim estimated = CDbl(maxChars) * LaserTextCharWidthBase * Math.Max(0.5R, textScale)
        Return Math.Max(Math.Max(LaserTextMinWidth, Math.Abs(viewWidth)), estimated)
    End Function

    Private Shared Function EstimateLaserLabelHeight(lineCount As Integer, textScale As Double) As Double
        Return Math.Max(1, lineCount) * LaserTextLineHeightBase * Math.Max(0.5R, textScale)
    End Function

    Private Sub InsertCenteredSheetText(sheet As Sheet, centerX As Double, y As Double, text As String, width As Double, Optional textScale As Double = LaserLabelTextScale)
        Dim x As Double = centerX - (Math.Max(LaserTextMinWidth, width) / 2.0R)
        InsertSheetText(sheet, x, y, text, textScale, centerAlign:=True)
    End Sub

    Private Sub InsertSheetText(sheet As Sheet, x As Double, y As Double, text As String, Optional textScale As Double = LaserLabelTextScale)
        InsertSheetText(sheet, x, y, text, textScale, centerAlign:=False)
    End Sub

    Private Sub InsertSheetText(sheet As Sheet, x As Double, y As Double, text As String, textScale As Double, centerAlign As Boolean)
        If sheet Is Nothing OrElse String.IsNullOrWhiteSpace(text) Then Return
        If Not IsFiniteCoord(x) OrElse Not IsFiniteCoord(y) Then
            LogLaser("[LASER][TEXT][SKIP] coordenadas no válidas x=" & x.ToString(CultureInfo.InvariantCulture) &
                     " y=" & y.ToString(CultureInfo.InvariantCulture))
            Return
        End If

        Dim cleanText As String = text.Replace(ControlChars.CrLf, System.Environment.NewLine).Replace(ControlChars.Cr, System.Environment.NewLine).Replace(ControlChars.Lf, System.Environment.NewLine).Trim()
        If cleanText.Length = 0 Then Return

        Try
            Dim boxes As TextBoxes = sheet.TextBoxes
            Dim tb As TextBox = boxes.Add(x, y, 0)
            tb.Text = cleanText
            ApplyTextBoxScale(tb, textScale)
            If centerAlign Then TryCenterTextBox(tb)
            LogLaser("[LASER][TEXT][ADD] scale=" & tb.TextScale.ToString("0.##", CultureInfo.InvariantCulture) &
                     " center=" & centerAlign.ToString() &
                     " """ & cleanText.Replace(System.Environment.NewLine, " | ") & """ @ " &
                     x.ToString("0.0000", CultureInfo.InvariantCulture) &
                     "," & y.ToString("0.0000", CultureInfo.InvariantCulture))
        Catch ex As Exception
            LogLaser("[LASER][TEXT][ERR] " & ex.Message)
            If _logger IsNot Nothing Then _logger.LogException("InsertSheetText", ex)
        End Try
    End Sub

    Private Shared Sub TryCenterTextBox(tb As TextBox)
        If tb Is Nothing Then Return
        For Each prop In New String() {"HorizontalAlignment", "Justification", "Alignment", "TextJustification"}
            Try
                CallByName(tb, prop, CallType.Let, 2)
                Return
            Catch
            End Try
            Try
                CallByName(tb, prop, CallType.Let, "Center")
                Return
            Catch
            End Try
        Next
    End Sub

    Private Shared Sub ApplyTextBoxScale(tb As TextBox, preferredScale As Double)
        If tb Is Nothing Then Return
        Dim candidates As Double() = {preferredScale, 4.0R, 2.0R, 1.0R, 0.5R}
        For Each s In candidates
            If s <= 0 Then Continue For
            Try
                tb.TextScale = s
                Return
            Catch
            End Try
        Next
    End Sub

    Private Shared Function IsFiniteCoord(v As Double) As Boolean
        Return Not Double.IsNaN(v) AndAlso Not Double.IsInfinity(v)
    End Function

    Private Function HideDottedAndBendLinesForLaserDxf(draftDoc As DraftDocument) As Integer
        If draftDoc Is Nothing Then Return 0
        Dim hidden As Integer = 0
        Try
            Dim sheets As Object = draftDoc.Sheets
            For si As Integer = 1 To CInt(sheets.Count)
                Dim sh As Sheet = Nothing
                Try : sh = CType(sheets.Item(si), Sheet) : Catch : sh = Nothing : End Try
                If sh Is Nothing Then Continue For
                Dim views As Object = Nothing
                Try : views = sh.DrawingViews : Catch : views = Nothing : End Try
                If views Is Nothing Then Continue For

                For vi As Integer = 1 To CInt(views.Count)
                    Dim dv As DrawingView = Nothing
                    Try : dv = CType(views.Item(vi), DrawingView) : Catch : dv = Nothing : End Try
                    If dv Is Nothing Then Continue For
                    Dim lines As Object = Nothing
                    Try : lines = dv.DVLines2d : Catch : lines = Nothing : End Try
                    If lines Is Nothing Then Continue For

                    For li As Integer = 1 To CInt(lines.Count)
                        Dim ln As Object = Nothing
                        Try : ln = lines.Item(li) : Catch : ln = Nothing : End Try
                        If ln Is Nothing Then Continue For
                        If ShouldSuppressLaserDxfLine(ln) Then
                            If TryHideDraftViewLine(ln) Then
                                hidden += 1
                                LogLaser("[LASER][DXF][HIDE_DOTTED] sheet=" & SafeLaserName(sh, "Sheet") &
                                         " view=" & SafeLaserName(dv, "DrawingView") &
                                         " line=" & li.ToString(CultureInfo.InvariantCulture) &
                                         " meta=" & BuildLaserLineMeta(ln))
                            End If
                        End If
                    Next
                Next
            Next
        Catch ex As Exception
            LogLaser("[LASER][DXF][HIDE_DOTTED][WARN] " & ex.Message)
        End Try
        Return hidden
    End Function

    Private Function ShouldSuppressLaserDxfLine(line As Object) As Boolean
        If line Is Nothing Then Return False
        Dim edgeType As Integer = ReadComInt(line, "EdgeType", Integer.MinValue)
        If edgeType <> Integer.MinValue AndAlso edgeType <> 1 Then Return True

        Dim styleText = BuildLaserLineMeta(line).ToLowerInvariant()
        Dim tokens As String() = {"dash", "dott", "hidden", "phantom", "center", "centre", "punte", "trazo", "pleg", "bend", "fold", "dobl"}
        For Each token In tokens
            If styleText.Contains(token) Then Return True
        Next

        Dim segmentedCount = ReadComInt(line, "SegmentedStyleCount", 0)
        If segmentedCount > 0 Then
            Dim segmentedStyle = TryReadSegmentedStyleText(line)
            Dim segLower = segmentedStyle.ToLowerInvariant()
            For Each token In tokens
                If segLower.Contains(token) Then Return True
            Next
        End If

        Return False
    End Function

    Private Function TryHideDraftViewLine(line As Object) As Boolean
        Try
            CallByName(line, "ShowHideEdgeOverride", CallType.Let, False)
            Return True
        Catch
        End Try
        Try
            CallByName(line, "Visible", CallType.Let, False)
            Return True
        Catch
        End Try
        Try
            CallByName(line, "Delete", CallType.Method)
            Return True
        Catch
        End Try
        Return False
    End Function

    Private Function BuildLaserLineMeta(line As Object) As String
        If line Is Nothing Then Return ""
        Dim parts As New List(Of String)()
        For Each prop In New String() {"EdgeType", "LineType", "Style", "StyleName", "LineStyle", "LineStyleName", "EdgeStyleName", "LinearStyleName", "Layer", "LayerName"}
            Dim value = ReadComText(line, prop)
            If Not String.IsNullOrWhiteSpace(value) Then parts.Add(prop & "=" & value)
        Next
        Dim seg = TryReadSegmentedStyleText(line)
        If Not String.IsNullOrWhiteSpace(seg) Then parts.Add("Segmented=" & seg)
        Return String.Join(";", parts)
    End Function

    Private Function TryReadSegmentedStyleText(line As Object) As String
        Try
            Dim count = ReadComInt(line, "SegmentedStyleCount", 0)
            If count <= 0 Then Return ""
            Dim parts As New List(Of String)()
            For i As Integer = 1 To Math.Min(count, 8)
                Dim x1 As Double = 0.0R, y1 As Double = 0.0R, x2 As Double = 0.0R, y2 As Double = 0.0R
                Dim style As Object = Nothing
                Try
                    CallByName(line, "GetSegmentedStyle", CallType.Method, i, x1, y1, x2, y2, style)
                    parts.Add(If(style Is Nothing, "", style.ToString()))
                Catch
                End Try
            Next
            Return String.Join(",", parts.Where(Function(s) Not String.IsNullOrWhiteSpace(s)))
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function ReadComInt(obj As Object, prop As String, fallback As Integer) As Integer
        Try
            Return CInt(CallByName(obj, prop, CallType.Get))
        Catch
            Return fallback
        End Try
    End Function

    Private Shared Function ReadComText(obj As Object, prop As String) As String
        Try
            Dim value = CallByName(obj, prop, CallType.Get)
            If value Is Nothing Then Return ""
            Return value.ToString()
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function SafeLaserName(obj As Object, fallback As String) As String
        Try
            Dim s = CStr(CallByName(obj, "Name", CallType.Get))
            If Not String.IsNullOrWhiteSpace(s) Then Return s
        Catch
        End Try
        Return fallback
    End Function

    Private Function SaveBendList(outDir As String, pieces As IList(Of LaserCutPieceInfo)) As String
        Dim path As String = IOPath.Combine(outDir, BendListFileName)
        Using sw As New StreamWriter(path, False, System.Text.Encoding.UTF8)
            sw.WriteLine("Piezas a plegar")
            sw.WriteLine("Fecha: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
            sw.WriteLine("")
            For Each p In pieces
                If Not p.Include OrElse Not p.IsSheetMetal Then Continue For
                If Not p.IsBent.GetValueOrDefault(False) Then Continue For
                LogLaser("[LASER][BEND_LIST][ADD] " & p.FileName)
                sw.WriteLine("Pieza: " & p.FileNameNoExt)
                sw.WriteLine("  Ruta PSM: " & p.FilePath)
                sw.WriteLine("  Espesor: " & If(p.ThicknessMm.HasValue, p.ThicknessMm.Value.ToString("0.###", CultureInfo.InvariantCulture) & " mm", p.ThicknessText))
                sw.WriteLine("  Cantidad: " & p.Quantity.ToString(CultureInfo.InvariantCulture))
                sw.WriteLine("  DFT individual: " & If(p.SourceDftPath, ""))
                sw.WriteLine("")
            Next
        End Using
        LogLaser("[LASER][BEND_LIST][SAVE] path=" & path)
        Return path
    End Function

    ''' <summary>Guarda DFT; en rutas UNC guarda primero en temp local (evita E_INVALIDARG de Solid Edge).</summary>
    Private Sub SaveDraftDocumentSafe(draftDoc As DraftDocument, destPath As String, stage As String)
        If draftDoc Is Nothing Then Throw New ArgumentNullException(NameOf(draftDoc))
        If String.IsNullOrWhiteSpace(destPath) Then Throw New ArgumentException("Ruta de destino vacía.", NameOf(destPath))

        Dim dir As String = IOPath.GetDirectoryName(destPath)
        If Not String.IsNullOrWhiteSpace(dir) Then Directory.CreateDirectory(dir)

        If Not IsUncPath(destPath) Then
            Try
                draftDoc.SaveAs(destPath)
                LogLaser("[LASER][" & stage & "][SAVE] direct path=" & destPath)
                Return
            Catch ex As Exception
                LogLaser("[LASER][" & stage & "][SAVE][RETRY] directo falló: " & ex.Message)
            End Try
        Else
            LogLaser("[LASER][" & stage & "][SAVE] UNC detectada, usando temp local")
        End If

        Dim ext As String = IOPath.GetExtension(destPath)
        If String.IsNullOrWhiteSpace(ext) Then ext = ".dft"
        Dim tempPath As String = IOPath.Combine(
            IOPath.GetTempPath(),
            "laser_" & stage & "_" & Guid.NewGuid().ToString("N") & ext)
        Try
            draftDoc.SaveAs(tempPath)
            File.Copy(tempPath, destPath, overwrite:=True)
            LogLaser("[LASER][" & stage & "][SAVE] via temp -> " & destPath)
        Catch ex As Exception
            Throw New Exception("No se pudo guardar " & stage & " en """ & destPath & """: " & ex.Message, ex)
        Finally
            Try
                If File.Exists(tempPath) Then File.Delete(tempPath)
            Catch
            End Try
        End Try
    End Sub

    Private Sub SaveDraftCopySafe(draftDoc As DraftDocument, destPath As String, stage As String)
        If draftDoc Is Nothing Then Throw New ArgumentNullException(NameOf(draftDoc))
        If String.IsNullOrWhiteSpace(destPath) Then Throw New ArgumentException("Ruta de destino vacía.", NameOf(destPath))

        Dim dir As String = IOPath.GetDirectoryName(destPath)
        If Not String.IsNullOrWhiteSpace(dir) Then Directory.CreateDirectory(dir)

        If Not IsUncPath(destPath) Then
            Try
                draftDoc.SaveCopyAs(destPath)
                LogLaser("[LASER][" & stage & "][SAVE] direct path=" & destPath)
                Return
            Catch ex As Exception
                LogLaser("[LASER][" & stage & "][SAVE][RETRY] SaveCopyAs directo falló: " & ex.Message)
                Try
                    draftDoc.SaveAs(destPath)
                    LogLaser("[LASER][" & stage & "][SAVE] SaveAs direct path=" & destPath)
                    Return
                Catch ex2 As Exception
                    LogLaser("[LASER][" & stage & "][SAVE][RETRY] SaveAs directo falló: " & ex2.Message)
                End Try
            End Try
        Else
            LogLaser("[LASER][" & stage & "][SAVE] UNC detectada, usando temp local")
        End If

        Dim ext As String = IOPath.GetExtension(destPath)
        If String.IsNullOrWhiteSpace(ext) Then ext = ".dxf"
        Dim tempPath As String = IOPath.Combine(
            IOPath.GetTempPath(),
            "laser_" & stage & "_" & Guid.NewGuid().ToString("N") & ext)
        Try
            Try
                draftDoc.SaveCopyAs(tempPath)
            Catch
                draftDoc.SaveAs(tempPath)
            End Try
            File.Copy(tempPath, destPath, overwrite:=True)
            LogLaser("[LASER][" & stage & "][SAVE] via temp -> " & destPath)
        Catch ex As Exception
            Throw New Exception("No se pudo exportar " & stage & " a """ & destPath & """: " & ex.Message, ex)
        Finally
            Try
                If File.Exists(tempPath) Then File.Delete(tempPath)
            Catch
            End Try
        End Try
    End Sub

    Private Shared Function IsUncPath(path As String) As Boolean
        If String.IsNullOrWhiteSpace(path) Then Return False
        Return path.Trim().StartsWith("\\", StringComparison.Ordinal)
    End Function

    Private Sub WriteSummaryLogs(list As List(Of LaserCutPieceInfo))
        Dim par = list.Where(Function(p) String.Equals(p.FileType, "PAR", StringComparison.OrdinalIgnoreCase)).Count()
        Dim psm = list.Where(Function(p) String.Equals(p.FileType, "PSM", StringComparison.OrdinalIgnoreCase)).Count()
        Dim inc = list.Where(Function(p) p.Include).Count()
        Dim qty = list.Where(Function(p) p.Include).Sum(Function(p) p.Quantity)
        Dim bend = list.Where(Function(p) p.IsSheetMetal AndAlso p.IsBent.GetValueOrDefault(False)).Count()
        LogLaser("[LASER][SUMMARY] par=" & par.ToString(CultureInfo.InvariantCulture) &
                 " psm=" & psm.ToString(CultureInfo.InvariantCulture) &
                 " included=" & inc.ToString(CultureInfo.InvariantCulture) &
                 " totalQty=" & qty.ToString(CultureInfo.InvariantCulture))
        LogLaser("[LASER][SUMMARY][BEND] count=" & bend.ToString(CultureInfo.InvariantCulture))
        For Each g In list.Where(Function(p) p.Include).GroupBy(Function(p) p.ThicknessMm.GetValueOrDefault(0))
            Dim c = g.Count()
            Dim q = g.Sum(Function(p) p.Quantity)
            LogLaser("[LASER][SUMMARY][THICKNESS] espesor=" & g.Key.ToString("0.###", CultureInfo.InvariantCulture) &
                     " count=" & c.ToString(CultureInfo.InvariantCulture) &
                     " qty=" & q.ToString(CultureInfo.InvariantCulture))
        Next
    End Sub

    Public Shared Function TryParseThicknessMm(text As String) As Double?
        If String.IsNullOrWhiteSpace(text) Then Return Nothing
        Dim s As String = text.Trim().Replace(",", ".")
        Dim m = System.Text.RegularExpressions.Regex.Match(s, "(\d+([.]\d+)?)")
        If Not m.Success Then Return Nothing
        Dim v As Double
        If Double.TryParse(m.Groups(1).Value, NumberStyles.Any, CultureInfo.InvariantCulture, v) AndAlso v > 0 Then
            Return v
        End If
        Return Nothing
    End Function

    Private Shared Function ConnectApplication(showSolidEdge As Boolean, ByRef createdByUs As Boolean) As Application
        createdByUs = False
        Try
            Return CType(Marshal.GetActiveObject("SolidEdge.Application"), Application)
        Catch
            Dim t = Type.GetTypeFromProgID("SolidEdge.Application")
            If t Is Nothing Then Return Nothing
            createdByUs = True
            Return CType(Activator.CreateInstance(t), Application)
        End Try
    End Function

    Private Shared Sub DoIdle(app As Application)
        Try : app.DoIdle() : Catch : End Try
    End Sub

    Private Shared Sub SafeUpdateView(dv As DrawingView)
        If dv Is Nothing Then Return
        Try : dv.Update() : Catch : End Try
    End Sub

    Private Shared Function TryGetViewRange(dv As DrawingView, ByRef xmin As Double, ByRef ymin As Double, ByRef xmax As Double, ByRef ymax As Double) As Boolean
        xmin = 0 : ymin = 0 : xmax = 0 : ymax = 0
        Try
            dv.Range(xmin, ymin, xmax, ymax)
            Return True
        Catch
            Return False
        End Try
    End Function

    Private Shared Sub MoveViewTopLeft(app As Application, dv As DrawingView, targetLeft As Double, targetTop As Double)
        If dv Is Nothing Then Return
        If Not IsFiniteCoord(targetLeft) OrElse Not IsFiniteCoord(targetTop) Then Return
        Dim xmin As Double, ymin As Double, xmax As Double, ymax As Double
        If Not TryGetViewRange(dv, xmin, ymin, xmax, ymax) Then Return
        Dim left As Double = Math.Min(xmin, xmax)
        Dim top As Double = Math.Max(ymin, ymax)
        Dim ox As Double = 0, oy As Double = 0
        Try
            dv.GetOrigin(ox, oy)
            dv.SetOrigin(ox + (targetLeft - left), oy + (targetTop - top))
            DoIdle(app)
        Catch
        End Try
    End Sub
End Class
