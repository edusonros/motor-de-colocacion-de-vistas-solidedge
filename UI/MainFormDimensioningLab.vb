Option Strict Off

Imports System.Diagnostics
Imports System.Drawing
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Extraer_dft_dxf_flatdxf.CleanDimensioning
Imports Extraer_dft_dxf_flatdxf.DimensioningCore
Imports Extraer_dft_dxf_flatdxf.DimensioningLab
Imports SolidEdgeDraft

Partial Public Class MainForm
    Private _dimensioningLabController As DVGeometryAuditController
    Private _tabPageDimensioningLab As TabPage
    Private _lblDimAuditPath As Label
    Private _lblDimAuditStatus As Label
    Private _txtDimAuditSummary As TextBox
    Private _treeDimAudit As TreeView
    Private _dgvDimAuditEntities As DataGridView
    Private _btnDimAuditLoadDft As Button
    Private _btnDimAuditExtract As Button
    Private _btnDimAuditExportCsv As Button
    Private _btnDimAuditOpenLogs As Button
    Private _btnTestDvLine2dCoords As Button
    Private _btnExtractDvGeom2Lines As Button
    Private _btnRunDimCoreV1 As Button
    Private _btnRunDimHoleV2 As Button
    Private _btnRunDimPatternV21 As Button
    Private _btnRunDimPatternV21Create As Button
    Private _btnRunDimPatternV3ChooseCreate As Button
    Private _btnRunDimPatternV22Probe As Button
    Private _btnRunDimPatternV22AnchorProbe As Button
    Private _btnRunCleanDimensioningV1 As Button
    Private _btnCleanDimDeleteAllDimensions As Button
    Private _lblCleanDimSmallSideMm As Label
    Private _numCleanDimSmallSideMm As NumericUpDown
    Private _dimAuditLoadedPath As String = ""
    Private _cleanDimSmallSideMinimumMmSnapshot As Double = 1.0R

    Private Sub InitDimensioningLabTabOnce()
        Static done As Boolean = False
        If done Then Return
        done = True
        If tabMotors Is Nothing Then Return

        _dimensioningLabController = New DVGeometryAuditController(Sub(msg) _logger?.Log(msg))
        _tabPageDimensioningLab = New TabPage With {
            .Name = "tabPageDimensioningLab",
            .Text = "Ensayos de Dimensioning",
            .Padding = New Padding(6),
            .BackColor = Color.FromArgb(48, 52, 56),
            .ForeColor = Color.FromArgb(245, 238, 230)
        }

        Dim root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 4}
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 122.0F))
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 138.0F))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 48.0F))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 52.0F))

        Dim top As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .Padding = New Padding(4)}
        top.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        top.RowStyles.Add(New RowStyle(SizeType.Absolute, 72.0F))
        top.RowStyles.Add(New RowStyle(SizeType.Absolute, 24.0F))
        top.RowStyles.Add(New RowStyle(SizeType.Absolute, 24.0F))

        Dim buttons As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill,
            .FlowDirection = FlowDirection.LeftToRight,
            .WrapContents = True,
            .AutoScroll = True,
            .Padding = New Padding(0, 2, 0, 0)
        }
        _btnDimAuditLoadDft = New Button With {.Text = "Cargar DFT para analizar geometría", .MinimumSize = New Size(250, 34), .AutoSize = True}
        _btnDimAuditExtract = New Button With {.Text = "Extraer geometría DrawingViews", .MinimumSize = New Size(245, 34), .AutoSize = True, .Enabled = False}
        _btnDimAuditExportCsv = New Button With {.Text = "Exportar CSV", .MinimumSize = New Size(120, 34), .AutoSize = True, .Enabled = False}
        _btnDimAuditOpenLogs = New Button With {.Text = "Abrir carpeta de logs", .MinimumSize = New Size(160, 34), .AutoSize = True}
        _btnTestDvLine2dCoords = New Button With {.Name = "btnTestDvLine2dCoords", .Text = "Probar coordenadas DVLine2d", .MinimumSize = New Size(220, 34), .AutoSize = True}
        _btnExtractDvGeom2Lines = New Button With {.Name = "btnExtractDvGeom2Lines", .Text = "Extraer líneas DVGEOM2", .MinimumSize = New Size(190, 34), .AutoSize = True}
        _btnRunDimCoreV1 = New Button With {.Name = "btnRunDimCoreV1", .Text = "Probar DIMCORE V1", .MinimumSize = New Size(170, 34), .AutoSize = True}
        _btnRunDimHoleV2 = New Button With {.Name = "btnRunDimHoleV2", .Text = "Probar agujeros DIMCORE V2", .MinimumSize = New Size(220, 34), .AutoSize = True}
        _btnRunDimPatternV21 = New Button With {.Name = "btnRunDimPatternV21", .Text = "Preview plan patrón agujeros V3.0", .MinimumSize = New Size(250, 34), .AutoSize = True}
        _btnRunDimPatternV21Create = New Button With {.Name = "btnRunDimPatternV21Create", .Text = "Acotar DFT cargado V3.0", .MinimumSize = New Size(220, 34), .AutoSize = True}
        _btnRunDimPatternV3ChooseCreate = New Button With {.Name = "btnRunDimPatternV3ChooseCreate", .Text = "Elegir DFT y acotar V3.0", .MinimumSize = New Size(230, 34), .AutoSize = True}
        _btnRunDimPatternV22Probe = New Button With {.Name = "btnRunDimPatternV22Probe", .Text = "Lab cota patrón V2.2", .MinimumSize = New Size(190, 34), .AutoSize = True}
        _btnRunDimPatternV22AnchorProbe = New Button With {.Name = "btnRunDimPatternV22AnchorProbe", .Text = "Lab anclaje centros V2.2", .MinimumSize = New Size(210, 34), .AutoSize = True}
        _btnRunCleanDimensioningV1 = New Button With {.Name = "btnRunCleanDimensioningV1", .Text = "Clean DIM V1 confirmar", .MinimumSize = New Size(210, 34), .AutoSize = True}
        _btnCleanDimDeleteAllDimensions = New Button With {.Name = "btnCleanDimDeleteAllDimensions", .Text = "Borrar cotas DFT", .MinimumSize = New Size(150, 34), .AutoSize = True}
        _lblCleanDimSmallSideMm = New Label With {.Text = "Mín. cota corta (mm)", .AutoSize = True, .TextAlign = ContentAlignment.MiddleLeft, .Margin = New Padding(12, 9, 4, 0)}
        _numCleanDimSmallSideMm = New NumericUpDown With {
            .Name = "numCleanDimSmallSideMm",
            .Minimum = 0.1D,
            .Maximum = 500D,
            .DecimalPlaces = 1,
            .Increment = 5D,
            .Value = 1D,
            .Width = 64,
            .Margin = New Padding(0, 5, 8, 0)
        }
        buttons.Controls.AddRange({_btnDimAuditLoadDft, _btnDimAuditExtract, _btnDimAuditExportCsv, _btnDimAuditOpenLogs, _btnTestDvLine2dCoords, _btnExtractDvGeom2Lines, _btnRunDimCoreV1, _btnRunDimHoleV2, _btnRunDimPatternV21, _btnRunDimPatternV21Create, _btnRunDimPatternV3ChooseCreate, _btnRunDimPatternV22Probe, _btnRunDimPatternV22AnchorProbe, _btnRunCleanDimensioningV1, _btnCleanDimDeleteAllDimensions, _lblCleanDimSmallSideMm, _numCleanDimSmallSideMm})

        _lblDimAuditStatus = New Label With {.Text = "Estado: Sin DFT", .Dock = DockStyle.Fill, .AutoEllipsis = True, .TextAlign = ContentAlignment.MiddleLeft}
        _lblDimAuditPath = New Label With {.Text = "Ruta DFT: (sin cargar)", .Dock = DockStyle.Fill, .AutoEllipsis = True, .TextAlign = ContentAlignment.MiddleLeft}
        top.Controls.Add(buttons, 0, 0)
        top.Controls.Add(_lblDimAuditStatus, 0, 1)
        top.Controls.Add(_lblDimAuditPath, 0, 2)

        _txtDimAuditSummary = New TextBox With {
            .Dock = DockStyle.Fill,
            .Multiline = True,
            .ReadOnly = True,
            .ScrollBars = ScrollBars.Vertical,
            .Font = New Font("Consolas", 9.0F),
            .Text = "Resumen: sin análisis."
        }

        _treeDimAudit = New TreeView With {.Dock = DockStyle.Fill, .HideSelection = False}
        _dgvDimAuditEntities = New DataGridView With {
            .Dock = DockStyle.Fill,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .ReadOnly = True,
            .RowHeadersVisible = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        }
        ConfigureDimensionAuditGrid()

        root.Controls.Add(top, 0, 0)
        root.Controls.Add(_txtDimAuditSummary, 0, 1)
        root.Controls.Add(_treeDimAudit, 0, 2)
        root.Controls.Add(_dgvDimAuditEntities, 0, 3)
        _tabPageDimensioningLab.Controls.Add(root)
        tabMotors.TabPages.Add(_tabPageDimensioningLab)

        AddHandler _btnDimAuditLoadDft.Click, AddressOf btnDimAuditLoadDft_Click
        AddHandler _btnDimAuditExtract.Click, AddressOf btnDimAuditExtract_Click
        AddHandler _btnDimAuditExportCsv.Click, AddressOf btnDimAuditExportCsv_Click
        AddHandler _btnDimAuditOpenLogs.Click, AddressOf btnDimAuditOpenLogs_Click
        AddHandler _btnTestDvLine2dCoords.Click, AddressOf btnTestDvLine2dCoords_Click
        AddHandler _btnExtractDvGeom2Lines.Click, AddressOf btnExtractDvGeom2Lines_Click
        AddHandler _btnRunDimCoreV1.Click, AddressOf btnRunDimCoreV1_Click
        AddHandler _btnRunDimHoleV2.Click, AddressOf btnRunDimHoleV2_Click
        AddHandler _btnRunDimPatternV21.Click, AddressOf btnRunDimPatternV21_Click
        AddHandler _btnRunDimPatternV21Create.Click, AddressOf btnRunDimPatternV21Create_Click
        AddHandler _btnRunDimPatternV3ChooseCreate.Click, AddressOf btnRunDimPatternV3ChooseCreate_Click
        AddHandler _btnRunDimPatternV22Probe.Click, AddressOf btnRunDimPatternV22Probe_Click
        AddHandler _btnRunDimPatternV22AnchorProbe.Click, AddressOf btnRunDimPatternV22AnchorProbe_Click
        AddHandler _btnRunCleanDimensioningV1.Click, AddressOf btnRunCleanDimensioningV1_Click
        AddHandler _btnCleanDimDeleteAllDimensions.Click, AddressOf btnCleanDimDeleteAllDimensions_Click
    End Sub

    Private Sub ConfigureDimensionAuditGrid()
        _dgvDimAuditEntities.Columns.Clear()
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditSheet", .HeaderText = "Sheet", .Width = 120})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditView", .HeaderText = "DrawingView", .Width = 150})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditMember", .HeaderText = "ModelMember", .Width = 180})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditKind", .HeaderText = "EntityKind", .Width = 130})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditIndex", .HeaderText = "EntityIndex", .Width = 80})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditClass", .HeaderText = "Orientation/Class", .Width = 120})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditSize", .HeaderText = "Length/Radius/Diameter", .Width = 150})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditPoints", .HeaderText = "Nº puntos", .Width = 82})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditRef", .HeaderText = "ReferenceExists", .Width = 104})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditRefKey", .HeaderText = "ReferenceKeyExists", .Width = 124})
        _dgvDimAuditEntities.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colAuditErrors", .HeaderText = "ErrorCount", .Width = 82})
    End Sub

    Private Async Sub btnDimAuditLoadDft_Click(sender As Object, e As EventArgs)
        Using ofd As New OpenFileDialog()
            ofd.Title = "Cargar DFT para analizar geometría"
            ofd.Filter = "Solid Edge Draft (*.dft)|*.dft|Todos los archivos (*.*)|*.*"
            If ofd.ShowDialog(Me) <> DialogResult.OK Then Return
            _dimAuditLoadedPath = ofd.FileName
        End Using

        SetDimensionAuditStatus("Cargando DFT...")
        Try
            Await StaComInvoker.Run(Function()
                                        _dimensioningLabController.LoadDft(_dimAuditLoadedPath)
                                        Return True
                                    End Function).ConfigureAwait(True)
            _lblDimAuditPath.Text = "Ruta DFT: " & _dimAuditLoadedPath
            _btnDimAuditExtract.Enabled = True
            SetDimensionAuditStatus("DFT cargado")
        Catch ex As Exception
            SetDimensionAuditStatus("Error cargando DFT")
            MessageBox.Show(ex.Message, "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Function PromptDimPatternDftPath(title As String) As Boolean
        Using ofd As New OpenFileDialog()
            ofd.Title = title
            ofd.Filter = "Solid Edge Draft (*.dft)|*.dft|Todos los archivos (*.*)|*.*"
            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) Then
                Try
                    ofd.InitialDirectory = Path.GetDirectoryName(_dimAuditLoadedPath)
                    ofd.FileName = Path.GetFileName(_dimAuditLoadedPath)
                Catch
                End Try
            End If
            If ofd.ShowDialog(Me) <> DialogResult.OK Then Return False
            _dimAuditLoadedPath = ofd.FileName
        End Using

        _lblDimAuditPath.Text = "Ruta DFT: " & _dimAuditLoadedPath
        _btnDimAuditExtract.Enabled = True
        SetDimensionAuditStatus("DFT seleccionado para acotar")
        Return True
    End Function

    Private Function EnsureDimPatternDftSelected() As Boolean
        If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then Return True
        Return PromptDimPatternDftPath("Elegir DFT para acotar con DIMPATTERN V3.0")
    End Function

    Private Async Sub btnDimAuditExtract_Click(sender As Object, e As EventArgs)
        If String.IsNullOrWhiteSpace(_dimAuditLoadedPath) Then
            MessageBox.Show("Primero carga un DFT.", "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        SetDimensionAuditStatus("Analizando")
        _btnDimAuditExtract.Enabled = False
        Try
            Dim snapshot = Await StaComInvoker.Run(Function() _dimensioningLabController.ExtractGeometry()).ConfigureAwait(True)
            BindDimensionAuditSnapshot(snapshot)
            _btnDimAuditExportCsv.Enabled = True
            SetDimensionAuditStatus(If(snapshot.Summary.ComErrorCount > 0, "Análisis terminado con errores", "Análisis terminado"))
        Catch ex As Exception
            SetDimensionAuditStatus("Análisis terminado con errores")
            MessageBox.Show(ex.Message, "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnDimAuditExtract.Enabled = True
        End Try
    End Sub

    Private Sub btnDimAuditExportCsv_Click(sender As Object, e As EventArgs)
        Try
            _dimensioningLabController.ExportLastSnapshotCsv()
            SetDimensionAuditStatus("CSV exportado")
            MessageBox.Show("CSV exportado en: " & DVGeometryAuditController.GetLogsFolder(), "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnDimAuditOpenLogs_Click(sender As Object, e As EventArgs)
        Try
            Dim folder = DVGeometryAuditController.GetLogsFolder()
            Process.Start(New ProcessStartInfo With {.FileName = folder, .UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Ensayos de Dimensioning", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Async Sub btnTestDvLine2dCoords_Click(sender As Object, e As EventArgs)
        _btnTestDvLine2dCoords.Enabled = False
        SetDimensionAuditStatus("DVLAB probando coordenadas DVLine2d...")
        Try
            Await StaComInvoker.Run(Function()
                                        RunDvLine2dCoordinateLab()
                                        Return True
                                    End Function).ConfigureAwait(True)
            SetDimensionAuditStatus("DVLAB finalizado")
        Catch ex As Exception
            SetDimensionAuditStatus("DVLAB terminado con error")
            MessageBox.Show(ex.Message, "DVLAB", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnTestDvLine2dCoords.Enabled = True
        End Try
    End Sub

    Private Async Sub btnExtractDvGeom2Lines_Click(sender As Object, e As EventArgs)
        _btnExtractDvGeom2Lines.Enabled = False
        SetDimensionAuditStatus("DVGEOM2 extrayendo líneas tipadas...")
        Try
            Dim snapshot = Await StaComInvoker.Run(Function() RunDvGeom2LineExtractionLab()).ConfigureAwait(True)
            BindDvGeom2Summary(snapshot)
            SetDimensionAuditStatus("DVGEOM2 finalizado")
        Catch ex As Exception
            SetDimensionAuditStatus("DVGEOM2 terminado con error")
            MessageBox.Show(ex.Message, "DVGEOM2", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnExtractDvGeom2Lines.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimCoreV1_Click(sender As Object, e As EventArgs)
        _btnRunDimCoreV1.Enabled = False
        SetDimensionAuditStatus("DIMCORE V1 en modo TestOneView...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimCoreV1Lab()).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMCORE V1 finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMCORE V1 terminado con error")
            MessageBox.Show(ex.Message, "DIMCORE V1", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimCoreV1.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimHoleV2_Click(sender As Object, e As EventArgs)
        _btnRunDimHoleV2.Enabled = False
        SetDimensionAuditStatus("DIMCORE V2 agujeros en modo Preview...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimHoleV2Lab(DimHoleMode.Preview)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMCORE V2 agujeros finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMCORE V2 agujeros terminado con error")
            MessageBox.Show(ex.Message, "DIMCORE V2 agujeros", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimHoleV2.Enabled = True
        End Try
    End Sub

    Private Function RunDimHoleV2Lab(mode As DimHoleMode) As DimHoleResult
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False
        Try
            OleMessageFilter.Register()
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If
            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")

            Dim logsFolder = DVGeometryAuditController.GetLogsFolder()
            Dim extractor As New DVGeom2Extractor(Sub(msg) _logger?.Log(msg))
            Dim lineSnapshot = extractor.ExtractDvLinesTypedFromDraft(draft, logsFolder, verboseLines:=False)
            Dim viewInfo = SelectDimHoleCurrentView(lineSnapshot)
            If viewInfo Is Nothing Then Throw New InvalidOperationException("DIMHOLE no encuentra la primera vista ortogonal aceptada por DVGEOM2.")
            Dim circleSnapshot = extractor.ExtractDVCirclesTypedFromView(viewInfo, logsFolder)
            Dim core As New DimensioningHoleCoreV2(Sub(msg) _logger?.Log(msg))
            Dim result = core.Run(draft, lineSnapshot, circleSnapshot, mode)
            BindDimHoleV2Summary(lineSnapshot, circleSnapshot, result)
            Return result
        Finally
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
        End Try
    End Function

    Private Function SelectDimHoleCurrentView(snapshot As DVGeom2Snapshot) As DVGeom2ViewInfo
        If snapshot Is Nothing Then Return Nothing
        Return snapshot.Views.
            Where(Function(v) v IsNot Nothing AndAlso v.UsableLines > 0 AndAlso v.HorizontalLines > 0 AndAlso v.VerticalLines > 0 AndAlso v.SheetMinX.HasValue AndAlso v.SheetMaxX.HasValue AndAlso v.SheetMinY.HasValue AndAlso v.SheetMaxY.HasValue AndAlso (CDbl(v.InclinedLines) / CDbl(Math.Max(1, v.TotalLines))) <= 0.2R).
            FirstOrDefault()
    End Function

    Private Function SelectDimPatternCandidateViews(snapshot As DVGeom2Snapshot) As List(Of DVGeom2ViewInfo)
        If snapshot Is Nothing Then Return New List(Of DVGeom2ViewInfo)()
        Return snapshot.Views.
            Where(Function(v) v IsNot Nothing AndAlso
                              v.UsableLines > 0 AndAlso
                              v.HorizontalLines > 0 AndAlso
                              v.VerticalLines > 0 AndAlso
                              v.SheetMinX.HasValue AndAlso v.SheetMaxX.HasValue AndAlso
                              v.SheetMinY.HasValue AndAlso v.SheetMaxY.HasValue AndAlso
                              (CDbl(v.InclinedLines) / CDbl(Math.Max(1, v.TotalLines))) <= 0.2R).
            OrderBy(Function(v) v.SheetName).
            ThenBy(Function(v) v.ViewName).
            ToList()
    End Function

    Private Async Sub btnRunDimPatternV21_Click(sender As Object, e As EventArgs)
        If Not EnsureDimPatternDftSelected() Then Return
        _btnRunDimPatternV21.Enabled = False
        SetDimensionAuditStatus("DIMPATTERN V3.0 en modo PreviewPatternPlan...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimPatternV21Lab(DimPatternMode.PreviewPatternPlan)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMPATTERN V3.0 plan finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMPATTERN V3.0 plan terminado con error")
            MessageBox.Show(ex.Message, "DIMPATTERN V3.0 plan", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimPatternV21.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimPatternV21Create_Click(sender As Object, e As EventArgs)
        If Not EnsureDimPatternDftSelected() Then Return
        _btnRunDimPatternV21Create.Enabled = False
        SetDimensionAuditStatus("DIMPATTERN V3.0 en modo TestCreatePatternCurrentView...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimPatternV21Lab(DimPatternMode.TestCreatePatternCurrentView)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMPATTERN V3.0 creación finalizada: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMPATTERN V3.0 creación terminada con error")
            MessageBox.Show(ex.Message, "DIMPATTERN V3.0 creación", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimPatternV21Create.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimPatternV3ChooseCreate_Click(sender As Object, e As EventArgs)
        If Not PromptDimPatternDftPath("Elegir DFT y acotar con DIMPATTERN V3.0") Then Return
        _btnRunDimPatternV3ChooseCreate.Enabled = False
        _btnRunDimPatternV21Create.Enabled = False
        SetDimensionAuditStatus("DIMPATTERN V3.0 acotando DFT elegido...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimPatternV21Lab(DimPatternMode.TestCreatePatternCurrentView)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMPATTERN V3.0 DFT elegido finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMPATTERN V3.0 DFT elegido terminado con error")
            MessageBox.Show(ex.Message, "DIMPATTERN V3.0 elegir y acotar", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimPatternV3ChooseCreate.Enabled = True
            _btnRunDimPatternV21Create.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimPatternV22Probe_Click(sender As Object, e As EventArgs)
        _btnRunDimPatternV22Probe.Enabled = False
        SetDimensionAuditStatus("DIMPATTERN V2.2 laboratorio de una cota temporal...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimPatternV21Lab(DimPatternMode.ProbeCreateOneDistance)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMPATTERN V2.2 lab finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMPATTERN V2.2 lab terminado con error")
            MessageBox.Show(ex.Message, "DIMPATTERN V2.2 lab", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimPatternV22Probe.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunDimPatternV22AnchorProbe_Click(sender As Object, e As EventArgs)
        _btnRunDimPatternV22AnchorProbe.Enabled = False
        SetDimensionAuditStatus("DIMPATTERN V2.2 laboratorio de anclajes de centro...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunDimPatternV21Lab(DimPatternMode.ProbeCenterAnchorCreation)).ConfigureAwait(True)
            SetDimensionAuditStatus("DIMPATTERN V2.2 lab anclaje finalizado: " & result.Reason)
        Catch ex As Exception
            SetDimensionAuditStatus("DIMPATTERN V2.2 lab anclaje terminado con error")
            MessageBox.Show(ex.Message, "DIMPATTERN V2.2 lab anclaje", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunDimPatternV22AnchorProbe.Enabled = True
        End Try
    End Sub

    Private Async Sub btnRunCleanDimensioningV1_Click(sender As Object, e As EventArgs)
        If Not EnsureCleanDimDftSelected() Then Return
        CaptureCleanDimCalibrationFromUi()
        _btnRunCleanDimensioningV1.Enabled = False
        SetDimensionAuditStatus("Clean DIM V1 escaneando DrawingViews...")
        Try
            Dim inspectResult = Await StaComInvoker.Run(Function() RunCleanDimV1Inspect()).ConfigureAwait(True)
            BindCleanDimV1Summary(inspectResult, "Inspección Clean DIM V1")

            _logger?.Log("[CLEAN_DIM][USER_SELECTION_PROMPT]")
            Dim rawSelection As String = Microsoft.VisualBasic.Interaction.InputBox(inspectResult.PromptText, "Clean DIM V1 - seleccionar vistas", "all-no-iso")
            If String.IsNullOrWhiteSpace(rawSelection) Then
                SetDimensionAuditStatus("Clean DIM V1 cancelado por selección vacía")
                _logger?.Log("[CLEAN_DIM][USER_SELECTION_INVALID] reason=empty_or_cancelled")
                Return
            End If

            SetDimensionAuditStatus("Clean DIM V1 generando estudio...")
            Dim studyResult = Await StaComInvoker.Run(Function() RunCleanDimV1Study(rawSelection)).ConfigureAwait(True)
            BindCleanDimV1Summary(studyResult, "Estudio Clean DIM V1")
            _logger?.Log("[CLEAN_DIM][CONFIRMATION_REQUIRED] studyPath=" & studyResult.StudyPath)

            Dim msg As String = "Estudio generado:" & Environment.NewLine &
                                studyResult.StudyPath & Environment.NewLine & Environment.NewLine &
                                "Vistas seleccionadas: " & studyResult.SelectedViewCount.ToString(CultureInfo.InvariantCulture) & Environment.NewLine &
                                "Cotas candidatas: " & studyResult.CandidateCount.ToString(CultureInfo.InvariantCulture) & Environment.NewLine & Environment.NewLine &
                                "¿Deseas ejecutar el dimensionamiento de estas vistas?"
            Dim confirm = MessageBox.Show(Me, msg, "Clean DIM V1 - confirmar creación de cotas", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            Dim accepted = (confirm = DialogResult.Yes)
            _logger?.Log("[CLEAN_DIM][CONFIRMATION_RESULT] accepted=" & accepted.ToString())
            If Not accepted Then
                _logger?.Log("[CLEAN_DIM][EXECUTION_ABORTED_BY_USER]")
                SetDimensionAuditStatus("Clean DIM V1: estudio generado, ejecución cancelada")
                Return
            End If

            SetDimensionAuditStatus("Clean DIM V1 creando cotas confirmadas...")
            Dim execResult = Await StaComInvoker.Run(Function() RunCleanDimV1Execute(rawSelection)).ConfigureAwait(True)
            BindCleanDimV1Summary(execResult, "Ejecución Clean DIM V1")
            SetDimensionAuditStatus("Clean DIM V1 finalizado: creadas=" & execResult.CreatedCount.ToString(CultureInfo.InvariantCulture) &
                                    " fallidas=" & execResult.FailedCount.ToString(CultureInfo.InvariantCulture))
            MessageBox.Show(Me,
                            "Clean DIM V1 finalizado." & Environment.NewLine &
                            "Cotas creadas: " & execResult.CreatedCount.ToString(CultureInfo.InvariantCulture) & Environment.NewLine &
                            "Fallos: " & execResult.FailedCount.ToString(CultureInfo.InvariantCulture) & Environment.NewLine &
                            "Informe: " & execResult.ExecutionPath,
                            "Clean DIM V1",
                            MessageBoxButtons.OK,
                            If(execResult.FailedCount = 0, MessageBoxIcon.Information, MessageBoxIcon.Warning))
        Catch ex As Exception
            SetDimensionAuditStatus("Clean DIM V1 terminado con error")
            MessageBox.Show(ex.Message, "Clean DIM V1", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnRunCleanDimensioningV1.Enabled = True
        End Try
    End Sub

    Private Async Sub btnCleanDimDeleteAllDimensions_Click(sender As Object, e As EventArgs)
        If Not EnsureCleanDimDftSelected() Then Return
        CaptureCleanDimCalibrationFromUi()

        Dim msg As String = "Se borrarán TODAS las cotas del DFT:" & Environment.NewLine &
                            _dimAuditLoadedPath & Environment.NewLine & Environment.NewLine &
                            "Esta acción guarda el DFT si borra cotas." & Environment.NewLine &
                            "¿Continuar?"
        If MessageBox.Show(Me, msg, "Borrar cotas DFT", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return

        _btnCleanDimDeleteAllDimensions.Enabled = False
        SetDimensionAuditStatus("Borrando todas las cotas del DFT...")
        Try
            Dim result = Await StaComInvoker.Run(Function() RunCleanDimV1DeleteAllDimensions()).ConfigureAwait(True)
            SetDimensionAuditStatus("Borrado de cotas finalizado: borradas=" & result.DeletedCount.ToString(CultureInfo.InvariantCulture) &
                                    " fallos=" & result.FailedCount.ToString(CultureInfo.InvariantCulture))
            MessageBox.Show(Me,
                            "Borrado de cotas finalizado." & Environment.NewLine &
                            "Cotas borradas: " & result.DeletedCount.ToString(CultureInfo.InvariantCulture) & Environment.NewLine &
                            "Fallos: " & result.FailedCount.ToString(CultureInfo.InvariantCulture),
                            "Borrar cotas DFT",
                            MessageBoxButtons.OK,
                            If(result.FailedCount = 0, MessageBoxIcon.Information, MessageBoxIcon.Warning))
        Catch ex As Exception
            SetDimensionAuditStatus("Borrado de cotas terminado con error")
            MessageBox.Show(ex.Message, "Borrar cotas DFT", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            _btnCleanDimDeleteAllDimensions.Enabled = True
        End Try
    End Sub

    Private Function EnsureCleanDimDftSelected() As Boolean
        If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then Return True
        Return PromptDimPatternDftPath("Elegir DFT para Clean DIM V1")
    End Function

    Private Function CreateCleanDimV1Engine() As CleanDimensioningEngineV1
        Dim engine As New CleanDimensioningEngineV1(Sub(msg) _logger?.Log(msg))
        engine.SmallSideMinimumRaw = GetCleanDimSmallSideMinimumRawFromSnapshot()
        _logger?.Log("[CLEAN_DIM][UI_CALIBRATION] smallSideMinimumRaw=" & engine.SmallSideMinimumRaw.ToString("0.############", CultureInfo.InvariantCulture) &
                     " smallSideMinimumMm=" & _cleanDimSmallSideMinimumMmSnapshot.ToString("0.###", CultureInfo.InvariantCulture))
        Return engine
    End Function

    Private Sub CaptureCleanDimCalibrationFromUi()
        If _numCleanDimSmallSideMm Is Nothing Then
            _cleanDimSmallSideMinimumMmSnapshot = 1.0R
        Else
            _cleanDimSmallSideMinimumMmSnapshot = CDbl(_numCleanDimSmallSideMm.Value)
        End If
        _logger?.Log("[CLEAN_DIM][UI_CALIBRATION_CAPTURE] smallSideMinimumMm=" &
                     _cleanDimSmallSideMinimumMmSnapshot.ToString("0.###", CultureInfo.InvariantCulture))
    End Sub

    Private Function GetCleanDimSmallSideMinimumRawFromSnapshot() As Double
        Return Math.Max(0.0000005R, _cleanDimSmallSideMinimumMmSnapshot / 1000.0R)
    End Function

    Private Function RunCleanDimV1Inspect() As CleanDimensioningRunResult
        Return RunCleanDimV1WithDraft(Function(draft)
                                          Dim engine = CreateCleanDimV1Engine()
                                          Dim views = engine.InspectDrawingViewsForDimensioning(draft)
                                          Return New CleanDimensioningRunResult With {
                                              .Success = True,
                                              .Reason = "inspect_completed",
                                              .ViewCount = views.Count,
                                              .Views = views,
                                              .PromptText = engine.BuildPromptText(views)
                                          }
                                      End Function)
    End Function

    Private Function RunCleanDimV1Study(rawSelection As String) As CleanDimensioningRunResult
        Return RunCleanDimV1WithDraft(Function(draft)
                                          Dim engine = CreateCleanDimV1Engine()
                                          Return engine.BuildDimensioningGeometryStudy(draft, rawSelection, GetCleanDimV1OutputFolder())
                                      End Function)
    End Function

    Private Function RunCleanDimV1Execute(rawSelection As String) As CleanDimensioningRunResult
        Return RunCleanDimV1WithDraft(Function(draft)
                                          Dim engine = CreateCleanDimV1Engine()
                                          Return engine.ExecuteConfirmedDimensioningPlan(draft, rawSelection, GetCleanDimV1OutputFolder())
                                      End Function)
    End Function

    Private Function RunCleanDimV1DeleteAllDimensions() As CleanDimensionDeleteResult
        Dim deleteResult As CleanDimensionDeleteResult = Nothing
        RunCleanDimV1WithDraft(Function(draft)
                                   Dim engine = CreateCleanDimV1Engine()
                                   deleteResult = engine.DeleteAllDraftDimensions(draft, saveAfterDelete:=True)
                                   Return New CleanDimensioningRunResult With {
                                       .Success = deleteResult.Success,
                                       .Reason = deleteResult.Reason,
                                       .CreatedCount = deleteResult.DeletedCount,
                                       .FailedCount = deleteResult.FailedCount
                                   }
                               End Function)
        If deleteResult Is Nothing Then
            deleteResult = New CleanDimensionDeleteResult With {.Success = False, .Reason = "delete_no_result", .FailedCount = 1}
        End If
        Return deleteResult
    End Function

    Private Function RunCleanDimV1WithDraft(work As Func(Of DraftDocument, CleanDimensioningRunResult)) As CleanDimensioningRunResult
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False
        Try
            OleMessageFilter.Register()
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If
            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")
            Return work(draft)
        Finally
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
        End Try
    End Function

    Private Function GetCleanDimV1OutputFolder() As String
        If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) Then
            Try
                Dim folder = Path.GetDirectoryName(_dimAuditLoadedPath)
                If Not String.IsNullOrWhiteSpace(folder) Then Return folder
            Catch
            End Try
        End If
        Return DVGeometryAuditController.GetLogsFolder()
    End Function

    Private Sub BindCleanDimV1Summary(result As CleanDimensioningRunResult, title As String)
        If InvokeRequired Then
            BeginInvoke(New Action(Of CleanDimensioningRunResult, String)(AddressOf BindCleanDimV1Summary), result, title)
            Return
        End If
        If result Is Nothing Then Return
        Dim lines As New List(Of String)()
        lines.Add(title)
        lines.Add("Reason=" & result.Reason)
        lines.Add("Views=" & result.ViewCount.ToString(CultureInfo.InvariantCulture))
        lines.Add("SelectedViews=" & result.SelectedViewCount.ToString(CultureInfo.InvariantCulture))
        lines.Add("Candidates=" & result.CandidateCount.ToString(CultureInfo.InvariantCulture))
        lines.Add("Created=" & result.CreatedCount.ToString(CultureInfo.InvariantCulture))
        lines.Add("Failed=" & result.FailedCount.ToString(CultureInfo.InvariantCulture))
        If Not String.IsNullOrWhiteSpace(result.StudyPath) Then lines.Add("Study=" & result.StudyPath)
        If Not String.IsNullOrWhiteSpace(result.SdkMatrixPath) Then lines.Add("SDKMatrix=" & result.SdkMatrixPath)
        If Not String.IsNullOrWhiteSpace(result.ExecutionPath) Then lines.Add("Execution=" & result.ExecutionPath)
        lines.Add("")
        If Not String.IsNullOrWhiteSpace(result.PromptText) Then
            lines.Add(result.PromptText)
        ElseIf result.Plan IsNot Nothing Then
            For Each st In result.Plan.ViewStudies
                If st Is Nothing OrElse st.View Is Nothing Then Continue For
                lines.Add("VIEW " & st.View.ViewIndex.ToString(CultureInfo.InvariantCulture) & " - " & st.View.ViewName & " - " & st.View.RoleCandidate.ToString())
                lines.Add("  líneas H/V/I=" & st.View.HorizontalLinesCount.ToString(CultureInfo.InvariantCulture) &
                          "/" & st.View.VerticalLinesCount.ToString(CultureInfo.InvariantCulture) &
                          "/" & st.View.InclinedLinesCount.ToString(CultureInfo.InvariantCulture) &
                          " círculos=" & st.View.CirclesCount.ToString(CultureInfo.InvariantCulture) &
                          " arcos=" & st.View.ArcsCount.ToString(CultureInfo.InvariantCulture))
                lines.Add("  cotas candidatas=" & st.Candidates.Count.ToString(CultureInfo.InvariantCulture))
            Next
        End If
        If _txtDimAuditSummary IsNot Nothing Then _txtDimAuditSummary.Text = String.Join(Environment.NewLine, lines)
    End Sub

    Private Function RunDimPatternV21Lab(mode As DimPatternMode) As DimPatternResult
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False
        Try
            OleMessageFilter.Register()
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If
            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")

            Dim logsFolder = DVGeometryAuditController.GetLogsFolder()
            Dim extractor As New DVGeom2Extractor(Sub(msg) _logger?.Log(msg))
            Dim lineSnapshot = extractor.ExtractDvLinesTypedFromDraft(draft, logsFolder, verboseLines:=False)
            Dim core As New DimensioningHolePatternCoreV21(Sub(msg) _logger?.Log(msg))
            Dim candidateViews = SelectDimPatternCandidateViews(lineSnapshot)
            If candidateViews.Count = 0 Then Throw New InvalidOperationException("DIMPATTERN no encuentra vistas ortogonales aceptadas por DVGEOM2.")

            If mode = DimPatternMode.PreviewPatternPlan OrElse mode = DimPatternMode.PreviewSymmetryPattern OrElse
               mode = DimPatternMode.ProbeCreateOneDistance OrElse mode = DimPatternMode.ProbeCenterAnchorCreation Then
                Dim viewInfo = candidateViews.First()
                Dim circleSnapshot = extractor.ExtractDVCirclesTypedFromView(viewInfo, logsFolder)
                Dim result = core.Run(draft, lineSnapshot, circleSnapshot, mode)
                BindDimPatternV21Summary(lineSnapshot, circleSnapshot, result)
                Return result
            End If

            Dim aggregate As New DimPatternResult With {.Success = True, .Reason = "pattern_all_orthogonal_views_created"}
            Dim lastCircleSnapshot As DVGeom2CircleSnapshot = Nothing
            Dim viewsTried As Integer = 0
            Dim viewsOk As Integer = 0
            For Each viewInfo In candidateViews
                Dim circleSnapshot = extractor.ExtractDVCirclesTypedFromView(viewInfo, logsFolder)
                lastCircleSnapshot = circleSnapshot
                If circleSnapshot Is Nothing OrElse circleSnapshot.UsableCircles <= 0 Then
                    _logger?.Log("[DIMPATTERN][MULTIVIEW][SKIP] view=" & viewInfo.ViewName & " reason=no_usable_circles")
                    Continue For
                End If
                viewsTried += 1
                _logger?.Log("[DIMPATTERN][MULTIVIEW][RUN] view=" & viewInfo.ViewName & " sheet=" & viewInfo.SheetName)
                Dim result = core.Run(draft, lineSnapshot, circleSnapshot, mode)
                aggregate.ChainOk += result.ChainOk
                aggregate.FailedCount += result.FailedCount
                aggregate.NoteOk = aggregate.NoteOk OrElse result.NoteOk
                aggregate.AxisOk = aggregate.AxisOk OrElse result.AxisOk
                aggregate.YOk = aggregate.YOk OrElse result.YOk
                aggregate.Symmetric = aggregate.Symmetric OrElse result.Symmetric
                If result.Plan IsNot Nothing Then aggregate.Plan = result.Plan
                If Not String.IsNullOrWhiteSpace(result.PlanArtifactPath) Then aggregate.PlanArtifactPath = result.PlanArtifactPath
                If Not String.IsNullOrWhiteSpace(result.CreateArtifactPath) Then aggregate.CreateArtifactPath = result.CreateArtifactPath
                If result.Success Then
                    viewsOk += 1
                Else
                    aggregate.Success = False
                End If
            Next

            aggregate.Reason = "pattern_multiview tried=" & viewsTried.ToString(Globalization.CultureInfo.InvariantCulture) &
                " ok=" & viewsOk.ToString(Globalization.CultureInfo.InvariantCulture)
            If viewsTried = 0 Then
                aggregate.Success = False
                aggregate.Reason = "pattern_multiview_no_views_with_holes"
            End If
            _logger?.Log("[DIMPATTERN][MULTIVIEW][SUMMARY] tried=" & viewsTried.ToString(Globalization.CultureInfo.InvariantCulture) &
                         " ok=" & viewsOk.ToString(Globalization.CultureInfo.InvariantCulture) &
                         " failed=" & aggregate.FailedCount.ToString(Globalization.CultureInfo.InvariantCulture))
            Try
                draft.Save()
                _logger?.Log("[DIMPATTERN][MULTIVIEW][SAVE] path=" & _dimAuditLoadedPath)
            Catch exSave As Exception
                _logger?.Log("[DIMPATTERN][MULTIVIEW][SAVE][WARN] " & exSave.Message)
            End Try
            BindDimPatternV21Summary(lineSnapshot, lastCircleSnapshot, aggregate)
            Return aggregate
        Finally
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
        End Try
    End Function

    Private Function RunDimCoreV1Lab() As DimCoreResult
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False
        Try
            OleMessageFilter.Register()
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If
            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")

            Dim extractor As New DVGeom2Extractor(Sub(msg) _logger?.Log(msg))
            Dim snapshot = extractor.ExtractDvLinesTypedFromDraft(draft, DVGeometryAuditController.GetLogsFolder(), verboseLines:=False)
            Dim core As New DimensioningCoreV1(Sub(msg) _logger?.Log(msg))
            Return core.RunDimCoreV1(draft, snapshot, DimCoreMode.TestOneView)
        Finally
            ' En DIMCORE dejamos el DFT abierto si ya lo estaba; si lo abrió el laboratorio, no se guarda.
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
        End Try
    End Function

    Private Function RunDvGeom2LineExtractionLab() As DVGeom2Snapshot
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False
        Try
            OleMessageFilter.Register()
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If
            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")

            Dim extractor As New DVGeom2Extractor(Sub(msg) _logger?.Log(msg))
            Return extractor.ExtractDvLinesTypedFromDraft(draft, DVGeometryAuditController.GetLogsFolder(), verboseLines:=False)
        Finally
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
        End Try
    End Function

    Private Sub BindDvGeom2Summary(snapshot As DVGeom2Snapshot)
        If snapshot Is Nothing Then Return
        If InvokeRequired Then
            BeginInvoke(New Action(Of DVGeom2Snapshot)(AddressOf BindDvGeom2Summary), snapshot)
            Return
        End If
        Dim s = snapshot.Summary
        Dim sb As New System.Text.StringBuilder()
        sb.AppendLine("DVGEOM2 - extracción tipada DVLine2d")
        sb.AppendLine("DFT: " & snapshot.DftPath)
        sb.AppendLine("Hojas: " & s.SheetCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Vistas: " & s.ViewCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Líneas: " & s.LineCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Usables: " & s.UsableLineCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Errores COM: " & s.ComErrorCount.ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("CSV: " & snapshot.LinesCsvPath)
        sb.AppendLine("Summary: " & snapshot.SummaryPath)
        For Each v In snapshot.Views.Take(20)
            sb.AppendLine("[VIEW] " & v.ViewName &
                          " total=" & v.TotalLines.ToString(CultureInfo.InvariantCulture) &
                          " usable=" & v.UsableLines.ToString(CultureInfo.InvariantCulture) &
                          " H=" & v.HorizontalLines.ToString(CultureInfo.InvariantCulture) &
                          " V=" & v.VerticalLines.ToString(CultureInfo.InvariantCulture) &
                          " I=" & v.InclinedLines.ToString(CultureInfo.InvariantCulture) &
                          " D=" & v.DegenerateLines.ToString(CultureInfo.InvariantCulture) &
                          " errors=" & v.ErrorCount.ToString(CultureInfo.InvariantCulture))
        Next
        If _txtDimAuditSummary IsNot Nothing Then _txtDimAuditSummary.Text = sb.ToString()
    End Sub

    Private Sub BindDimHoleV2Summary(lineSnapshot As DVGeom2Snapshot, circleSnapshot As DVGeom2CircleSnapshot, result As DimHoleResult)
        If InvokeRequired Then
            BeginInvoke(New Action(Of DVGeom2Snapshot, DVGeom2CircleSnapshot, DimHoleResult)(AddressOf BindDimHoleV2Summary), lineSnapshot, circleSnapshot, result)
            Return
        End If
        Dim sb As New System.Text.StringBuilder()
        sb.AppendLine("DIMCORE V2 - agujeros (Preview)")
        sb.AppendLine("DFT: " & If(lineSnapshot Is Nothing, "", lineSnapshot.DftPath))
        sb.AppendLine("Vista: " & If(circleSnapshot Is Nothing, "", circleSnapshot.ViewName))
        sb.AppendLine("Círculos: " & If(circleSnapshot Is Nothing, 0, circleSnapshot.TotalCircles).ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("Círculos usables: " & If(circleSnapshot Is Nothing, 0, circleSnapshot.UsableCircles).ToString(CultureInfo.InvariantCulture))
        sb.AppendLine("CSV círculos: " & If(circleSnapshot Is Nothing, "", circleSnapshot.CirclesCsvPath))
        If result IsNot Nothing Then
            sb.AppendLine("Resultado: " & If(result.Success, "OK", "PARTIAL/FAIL") & " reason=" & result.Reason)
            sb.AppendLine("Procesados: " & result.Processed.ToString(CultureInfo.InvariantCulture) &
                          " | DiamOK=" & result.DiamOk.ToString(CultureInfo.InvariantCulture) &
                          " | PosXOK=" & result.PosXOk.ToString(CultureInfo.InvariantCulture) &
                          " | PosYOK=" & result.PosYOk.ToString(CultureInfo.InvariantCulture) &
                          " | Fail=" & result.Fail.ToString(CultureInfo.InvariantCulture))
        End If
        If circleSnapshot IsNot Nothing Then
            For Each c In circleSnapshot.Circles.Take(20)
                sb.AppendLine("[CIRCLE] idx=" & c.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                              " centerRaw=(" & FmtDvLab(c.RawCenterX) & ";" & FmtDvLab(c.RawCenterY) & ")" &
                              " centerSheet=(" & FmtDvLab(c.SheetCenterX) & ";" & FmtDvLab(c.SheetCenterY) & ")" &
                              " diameterRaw=" & FmtDvLab(c.RawDiameter) &
                              " usable=" & c.Usable.ToString())
            Next
        End If
        If _txtDimAuditSummary IsNot Nothing Then _txtDimAuditSummary.Text = sb.ToString()
    End Sub

    Private Sub BindDimPatternV21Summary(lineSnapshot As DVGeom2Snapshot, circleSnapshot As DVGeom2CircleSnapshot, result As DimPatternResult)
        If InvokeRequired Then
            BeginInvoke(New Action(Of DVGeom2Snapshot, DVGeom2CircleSnapshot, DimPatternResult)(AddressOf BindDimPatternV21Summary), lineSnapshot, circleSnapshot, result)
            Return
        End If
        Dim sb As New System.Text.StringBuilder()
        sb.AppendLine("DIMPATTERN V3.0 - plan general de patrón de agujeros")
        sb.AppendLine("DFT: " & If(lineSnapshot Is Nothing, "", lineSnapshot.DftPath))
        sb.AppendLine("Vista: " & If(circleSnapshot Is Nothing, "", circleSnapshot.ViewName))
        sb.AppendLine("Círculos: " & If(circleSnapshot Is Nothing, 0, circleSnapshot.TotalCircles).ToString(CultureInfo.InvariantCulture))
        If result IsNot Nothing Then
            sb.AppendLine("Resultado: " & If(result.Success, "OK", "PARTIAL/FAIL") & " reason=" & result.Reason)
            sb.AppendLine("Simétrico: " & result.Symmetric.ToString() &
                          " | AxisOK=" & result.AxisOk.ToString() &
                          " | NoteOK=" & result.NoteOk.ToString() &
                          " | ChainOK=" & result.ChainOk.ToString(CultureInfo.InvariantCulture) &
                          " | YOK=" & result.YOk.ToString())
            If result.Plan IsNot Nothing Then
                Dim plan = result.Plan
                sb.AppendLine("Plan TXT: " & plan.PlanArtifactPath)
                If Not String.IsNullOrWhiteSpace(result.CreateArtifactPath) Then sb.AppendLine("Create TXT: " & result.CreateArtifactPath)
                sb.AppendLine("PatternType: " & plan.PatternType.ToString())
                sb.AppendLine("Holes: " & plan.HoleCount.ToString(CultureInfo.InvariantCulture) &
                              " | Rows=" & plan.Rows.Count.ToString(CultureInfo.InvariantCulture) &
                              " | Cols=" & plan.Columns.Count.ToString(CultureInfo.InvariantCulture) &
                              " | DiamGroups=" & plan.DiameterGroups.Count.ToString(CultureInfo.InvariantCulture))
                sb.AppendLine("Symmetry: " & plan.Symmetry.Mode.ToString() &
                              " axisX=" & FmtDvLab(plan.Symmetry.AxisX) &
                              " axisY=" & FmtDvLab(plan.Symmetry.AxisY))
                sb.AppendLine("Planned dims=" & plan.PlannedDimensions.Count.ToString(CultureInfo.InvariantCulture) &
                              " | notes=" & plan.PlannedAnnotations.Count.ToString(CultureInfo.InvariantCulture) &
                              " | centerlines=" & plan.PlannedCenterlines.Count.ToString(CultureInfo.InvariantCulture))
                For Each d In plan.PlannedDimensions.Take(20)
                    sb.AppendLine("[PLAN_DIM] " & d.Name &
                                  " type=" & d.DimType &
                                  " expected=" & FmtDvLab(d.ExpectedValueRaw) &
                                  " from=" & d.FromRole &
                                  " to=" & d.ToRole)
                Next
                For Each a In plan.PlannedAnnotations.Take(10)
                    sb.AppendLine("[PLAN_NOTE] " & a.Text &
                                  " target=" & If(a.TargetHole Is Nothing, "", a.TargetHole.CircleIndex.ToString(CultureInfo.InvariantCulture)))
                Next
                For Each c In plan.PlannedCenterlines.Take(10)
                    sb.AppendLine("[PLAN_CENTERLINE] " & c.Name &
                                  " rawStart=(" & FmtDvLab(c.RawStartX) & ";" & FmtDvLab(c.RawStartY) & ")" &
                                  " rawEnd=(" & FmtDvLab(c.RawEndX) & ";" & FmtDvLab(c.RawEndY) & ")")
                Next
            End If
            If result.Pattern IsNot Nothing Then
                Dim p = result.Pattern
                sb.AppendLine("Diámetro patrón: Ø" & (p.DiameterRaw * 1000.0R).ToString("0.###", CultureInfo.InvariantCulture))
                sb.AppendLine("Eje simetría raw Y: " & FmtDvLab(p.SymmetryY))
                sb.AppendLine("Nota prevista: " & p.NoteText)
                sb.AppendLine("Cadena X raw: " &
                              FmtDvLab(p.ChainD1) & " | " &
                              FmtDvLab(p.ChainD2) & " | " &
                              FmtDvLab(p.ChainD3) & " | " &
                              FmtDvLab(p.ChainD4))
                sb.AppendLine("Cota Y fila superior raw: " & FmtDvLab(p.TopRowYDim))
                sb.AppendLine("Fila superior:")
                For Each c In p.TopRow
                    sb.AppendLine("  idx=" & c.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                                  " centerRaw=(" & FmtDvLab(c.RawCenterX) & ";" & FmtDvLab(c.RawCenterY) & ")")
                Next
                sb.AppendLine("Fila inferior:")
                For Each c In p.BottomRow
                    sb.AppendLine("  idx=" & c.CircleIndex.ToString(CultureInfo.InvariantCulture) &
                                  " centerRaw=(" & FmtDvLab(c.RawCenterX) & ";" & FmtDvLab(c.RawCenterY) & ")")
                Next
            End If
        End If
        sb.AppendLine("CSV círculos: " & If(circleSnapshot Is Nothing, "", circleSnapshot.CirclesCsvPath))
        If _txtDimAuditSummary IsNot Nothing Then _txtDimAuditSummary.Text = sb.ToString()
    End Sub

    Private Sub RunDvLine2dCoordinateLab()
        Dim labLines As New List(Of String)()
        Dim app As SolidEdgeFramework.Application = Nothing
        Dim draft As DraftDocument = Nothing
        Dim openedForLab As Boolean = False
        Dim createdApp As Boolean = False

        Try
            OleMessageFilter.Register()
            LogDvLab(labLines, "[DVLAB][ENTER]")

            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                    Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                    If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                    app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                    createdApp = True
                Else
                    Throw New InvalidOperationException("No hay Solid Edge activo ni DFT cargado en la pestaña.")
                End If
            End Try

            If Not String.IsNullOrWhiteSpace(_dimAuditLoadedPath) AndAlso File.Exists(_dimAuditLoadedPath) Then
                Dim openDoc As Object = FindOpenDraftForDvLab(app, _dimAuditLoadedPath)
                If openDoc Is Nothing Then
                    openDoc = app.Documents.Open(_dimAuditLoadedPath)
                    openedForLab = True
                End If
                draft = TryCast(openDoc, DraftDocument)
            Else
                draft = TryCast(app.ActiveDocument, DraftDocument)
            End If

            If draft Is Nothing Then Throw New InvalidCastException("El documento activo/seleccionado no es DraftDocument.")
            LogDvLab(labLines, "[DVLAB][DOC] path=" & SafeDvLabDocPath(draft))

            Dim selectedSheet As Sheet = Nothing
            Dim selectedViews As DrawingViews = Nothing
            For si As Integer = 1 To CInt(draft.Sheets.Count)
                Dim sh As Sheet = Nothing
                Try : sh = CType(draft.Sheets.Item(si), Sheet) : Catch : sh = Nothing : End Try
                If sh Is Nothing Then Continue For
                LogDvLab(labLines, "[DVLAB][SHEET][TRY] name=" & SafeDvLabName(sh, "Sheet" & si.ToString(CultureInfo.InvariantCulture)))
                Dim views As DrawingViews = Nothing
                Dim viewCount As Integer = 0
                Try
                    views = sh.DrawingViews
                    viewCount = CInt(views.Count)
                Catch
                    views = Nothing
                    viewCount = 0
                End Try
                If views IsNot Nothing AndAlso viewCount > 0 Then
                    selectedSheet = sh
                    selectedViews = views
                    LogDvLab(labLines, "[DVLAB][SHEET][SELECT] name=" & SafeDvLabName(sh, "Sheet" & si.ToString(CultureInfo.InvariantCulture)) &
                             " views=" & viewCount.ToString(CultureInfo.InvariantCulture))
                    Exit For
                End If
            Next

            If selectedSheet Is Nothing OrElse selectedViews Is Nothing Then
                LogDvLab(labLines, "[DVLAB][RESULT] FAIL reason=No sheet with DrawingViews")
                Return
            End If

            Dim selectedView As DrawingView = Nothing
            Dim selectedLineCount As Integer = 0
            For vi As Integer = 1 To CInt(selectedViews.Count)
                Dim dv As DrawingView = Nothing
                Try : dv = CType(selectedViews.Item(vi), DrawingView) : Catch : dv = Nothing : End Try
                If dv Is Nothing Then Continue For
                LogDvLab(labLines, "[DVLAB][VIEW][TRY] name=" & SafeDvLabName(dv, "DrawingView" & vi.ToString(CultureInfo.InvariantCulture)))
                Dim nLines As Integer = 0
                Try : nLines = CInt(dv.DVLines2d.Count) : Catch : nLines = 0 : End Try
                If nLines > 0 Then
                    selectedView = dv
                    selectedLineCount = nLines
                    LogDvLab(labLines, "[DVLAB][VIEW][SELECT] name=" & SafeDvLabName(dv, "DrawingView" & vi.ToString(CultureInfo.InvariantCulture)) &
                             " dvLines=" & nLines.ToString(CultureInfo.InvariantCulture))
                    Exit For
                End If
            Next

            If selectedView Is Nothing Then
                LogDvLab(labLines, "[DVLAB][RESULT] FAIL reason=No DrawingView with DVLines2d")
                Return
            End If

            Dim selectedLine As DVLine2d = Nothing
            Dim selectedLineIndex As Integer = 0
            Dim firstLineType As String = ""
            Dim maxProbe As Integer = Math.Min(10, selectedLineCount)
            For li As Integer = 1 To maxProbe
                Dim candidate As DVLine2d = Nothing
                Try : candidate = CType(selectedView.DVLines2d.Item(li), DVLine2d) : Catch : candidate = Nothing : End Try
                If candidate Is Nothing Then Continue For

                Dim px1 As Double = -9999.0
                Dim py1 As Double = -9999.0
                Dim px2 As Double = -9999.0
                Dim py2 As Double = -9999.0
                candidate.GetStartPoint(px1, py1)
                candidate.GetEndPoint(px2, py2)
                Dim plen As Double = Math.Sqrt(Math.Pow(px2 - px1, 2.0) + Math.Pow(py2 - py1, 2.0))

                If li = 1 Then
                    firstLineType = candidate.GetType().Name
                    LogDvLab(labLines, "[DVLAB][LINE][SELECT] idx=1 type=" & firstLineType)
                End If

                If plen > 0.000000001 Then
                    selectedLine = candidate
                    selectedLineIndex = li
                    If li > 1 Then LogDvLab(labLines, "[DVLAB][LINE][SELECT] idx=" & li.ToString(CultureInfo.InvariantCulture) & " reason=first_positive_length")
                    Exit For
                End If

                If li = 1 Then
                    LogDvLab(labLines, "[DVLAB][LINE][SKIP] idx=1 reason=zero_length")
                Else
                    LogDvLab(labLines, "[DVLAB][LINE][SKIP] idx=" & li.ToString(CultureInfo.InvariantCulture) & " reason=zero_length")
                End If
            Next

            If selectedLine Is Nothing Then
                LogDvLab(labLines, "[DVLAB][RESULT] FAIL reason=Degenerate DVLine2d")
                Return
            End If

            Dim x1 As Double = -9999.0
            Dim y1 As Double = -9999.0
            Dim x2 As Double = -9999.0
            Dim y2 As Double = -9999.0
            LogDvLab(labLines, "[DVLAB][RAW][INIT] x1=-9999 y1=-9999 x2=-9999 y2=-9999")
            LogDvLab(labLines, "[DVLAB][RAW][START][TRY]")
            selectedLine.GetStartPoint(x1, y1)
            LogDvLab(labLines, "[DVLAB][RAW][START][OK] x=" & FmtDvLab(x1) & " y=" & FmtDvLab(y1))
            LogDvLab(labLines, "[DVLAB][RAW][END][TRY]")
            selectedLine.GetEndPoint(x2, y2)
            LogDvLab(labLines, "[DVLAB][RAW][END][OK] x=" & FmtDvLab(x2) & " y=" & FmtDvLab(y2))

            Dim rawDx As Double = x2 - x1
            Dim rawDy As Double = y2 - y1
            Dim rawLen As Double = Math.Sqrt(rawDx * rawDx + rawDy * rawDy)
            LogDvLab(labLines, "[DVLAB][RAW][DELTA] dx=" & FmtDvLab(rawDx) & " dy=" & FmtDvLab(rawDy) & " length=" & FmtDvLab(rawLen))

            Dim xmin As Double = -9999.0
            Dim ymin As Double = -9999.0
            Dim xmax As Double = -9999.0
            Dim ymax As Double = -9999.0
            LogDvLab(labLines, "[DVLAB][RANGE][TRY]")
            selectedLine.Range(xmin, ymin, xmax, ymax)
            LogDvLab(labLines, "[DVLAB][RANGE][OK] xmin=" & FmtDvLab(xmin) & " ymin=" & FmtDvLab(ymin) &
                     " xmax=" & FmtDvLab(xmax) & " ymax=" & FmtDvLab(ymax))

            Dim xs1 As Double = -9999.0
            Dim ys1 As Double = -9999.0
            LogDvLab(labLines, "[DVLAB][SHEET][START][INIT] xs=-9999 ys=-9999")
            LogDvLab(labLines, "[DVLAB][SHEET][START][TRY]")
            selectedView.ViewToSheet(x1, y1, xs1, ys1)
            LogDvLab(labLines, "[DVLAB][SHEET][START][OK] xs=" & FmtDvLab(xs1) & " ys=" & FmtDvLab(ys1))

            Dim xs2 As Double = -9999.0
            Dim ys2 As Double = -9999.0
            LogDvLab(labLines, "[DVLAB][SHEET][END][INIT] xs=-9999 ys=-9999")
            LogDvLab(labLines, "[DVLAB][SHEET][END][TRY]")
            selectedView.ViewToSheet(x2, y2, xs2, ys2)
            LogDvLab(labLines, "[DVLAB][SHEET][END][OK] xs=" & FmtDvLab(xs2) & " ys=" & FmtDvLab(ys2))

            Dim sheetDx As Double = xs2 - xs1
            Dim sheetDy As Double = ys2 - ys1
            Dim sheetLen As Double = Math.Sqrt(sheetDx * sheetDx + sheetDy * sheetDy)
            LogDvLab(labLines, "[DVLAB][SHEET][DELTA] dx=" & FmtDvLab(sheetDx) & " dy=" & FmtDvLab(sheetDy) & " length=" & FmtDvLab(sheetLen))

            Dim rawStillInit As Boolean = (x1 = -9999.0 OrElse y1 = -9999.0 OrElse x2 = -9999.0 OrElse y2 = -9999.0)
            Dim rawAllZero As Boolean = (x1 = 0.0 AndAlso y1 = 0.0 AndAlso x2 = 0.0 AndAlso y2 = 0.0)
            Dim rawLengthPositive As Boolean = (rawLen > 0.000000001)
            Dim sheetStillInit As Boolean = (xs1 = -9999.0 OrElse ys1 = -9999.0 OrElse xs2 = -9999.0 OrElse ys2 = -9999.0)
            Dim sheetAllZero As Boolean = (xs1 = 0.0 AndAlso ys1 = 0.0 AndAlso xs2 = 0.0 AndAlso ys2 = 0.0)
            Dim sheetLengthPositive As Boolean = (sheetLen > 0.000000001)
            LogDvLab(labLines, "[DVLAB][SANITY] rawStillInit=" & rawStillInit.ToString() &
                     " rawAllZero=" & rawAllZero.ToString() &
                     " rawLengthPositive=" & rawLengthPositive.ToString() &
                     " sheetStillInit=" & sheetStillInit.ToString() &
                     " sheetAllZero=" & sheetAllZero.ToString() &
                     " sheetLengthPositive=" & sheetLengthPositive.ToString())

            Dim reason As String = "DVLine2d coordinates usable"
            Dim ok As Boolean = True
            If rawStillInit Then
                ok = False : reason = "ByRef not modified"
            ElseIf rawAllZero Then
                ok = False : reason = "Coordinates returned all zero"
            ElseIf Not rawLengthPositive Then
                ok = False : reason = "Degenerate DVLine2d"
            ElseIf sheetStillInit Then
                ok = False : reason = "ViewToSheet ByRef not modified"
            ElseIf Not sheetLengthPositive Then
                ok = False : reason = "ViewToSheet returned degenerate coordinates"
            End If
            LogDvLab(labLines, "[DVLAB][RESULT] " & If(ok, "OK", "FAIL") & " reason=" & reason)
        Catch ex As Exception
            LogDvLab(labLines, "[DVLAB][RESULT] FAIL reason=" & OneLineDvLab(ex.Message))
        Finally
            Try
                If openedForLab AndAlso draft IsNot Nothing Then draft.Close(False)
            Catch
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
            Try
                If createdApp AndAlso app IsNot Nothing Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
            PostDvLabSummary(labLines)
        End Try
    End Sub

    Private Function FindOpenDraftForDvLab(app As SolidEdgeFramework.Application, dftPath As String) As Object
        If app Is Nothing OrElse String.IsNullOrWhiteSpace(dftPath) Then Return Nothing
        Dim wanted As String = Path.GetFullPath(dftPath)
        Try
            Dim docs As Object = app.Documents
            Dim count As Integer = CInt(docs.Count)
            For i As Integer = 1 To count
                Dim doc As Object = Nothing
                Try : doc = docs.Item(i) : Catch : doc = Nothing : End Try
                If doc Is Nothing Then Continue For
                Dim full As String = ""
                Try : full = CStr(doc.FullName) : Catch : full = "" : End Try
                If Not String.IsNullOrWhiteSpace(full) AndAlso
                   String.Equals(Path.GetFullPath(full), wanted, StringComparison.OrdinalIgnoreCase) Then
                    Return doc
                End If
            Next
        Catch
        End Try
        Return Nothing
    End Function

    Private Function SafeDvLabDocPath(draft As DraftDocument) As String
        Try
            Dim full As String = CStr(draft.FullName)
            If Not String.IsNullOrWhiteSpace(full) Then Return full
        Catch
        End Try
        Return "(active draft)"
    End Function

    Private Function SafeDvLabName(obj As Object, fallback As String) As String
        Try
            Dim name As String = CStr(obj.Name)
            If Not String.IsNullOrWhiteSpace(name) Then Return name
        Catch
        End Try
        Return fallback
    End Function

    Private Sub LogDvLab(lines As List(Of String), line As String)
        If lines IsNot Nothing Then lines.Add(line)
        Try
            _logger?.Log(line)
        Catch
        End Try
    End Sub

    Private Sub PostDvLabSummary(lines As List(Of String))
        If InvokeRequired Then
            BeginInvoke(New Action(Of List(Of String))(AddressOf PostDvLabSummary), lines)
            Return
        End If
        Try
            If _txtDimAuditSummary IsNot Nothing Then
                _txtDimAuditSummary.Text = String.Join(Environment.NewLine, If(lines, New List(Of String)()))
            End If
        Catch
        End Try
    End Sub

    Private Shared Function FmtDvLab(value As Double) As String
        Return value.ToString("0.############", CultureInfo.InvariantCulture)
    End Function

    Private Shared Function OneLineDvLab(value As String) As String
        Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
    End Function

    Private Sub BindDimensionAuditSnapshot(snapshot As DVGeometrySnapshot)
        If snapshot Is Nothing Then Return
        BindDimensionAuditSummary(snapshot)
        BindDimensionAuditTree(snapshot)
        BindDimensionAuditGrid(snapshot)
    End Sub

    Private Sub BindDimensionAuditSummary(snapshot As DVGeometrySnapshot)
        Dim s = snapshot.Summary
        _txtDimAuditSummary.Text =
            "DFT: " & snapshot.DftPath & Environment.NewLine &
            "Logs: " & snapshot.LogFolder & Environment.NewLine &
            "Hojas: " & s.SheetCount & Environment.NewLine &
            "DrawingViews: " & s.DrawingViewCount & Environment.NewLine &
            "ModelMembers: " & s.ModelMemberCount & Environment.NewLine &
            "DVLines2d: " & s.DVLines2dCount & " | DVArcs2d: " & s.DVArcs2dCount & " | DVCircles2d: " & s.DVCircles2dCount & Environment.NewLine &
            "DVEllipses2d: " & s.DVEllipses2dCount & " | DVEllipticalArcs2d: " & s.DVEllipticalArcs2dCount & Environment.NewLine &
            "DVLineStrings2d: " & s.DVLineStrings2dCount & " | DVPoints2d: " & s.DVPoints2dCount & " | DVBSplineCurves2d: " & s.DVBSplineCurves2dCount & Environment.NewLine &
            "GraphicMembers: " & s.GraphicMemberCount & Environment.NewLine &
            "Errores COM: " & s.ComErrorCount & Environment.NewLine &
            "summary: " & snapshot.SummaryLogPath & Environment.NewLine &
            "entities: " & snapshot.EntitiesCsvPath & Environment.NewLine &
            "points: " & snapshot.PointsCsvPath
    End Sub

    Private Sub BindDimensionAuditTree(snapshot As DVGeometrySnapshot)
        _treeDimAudit.BeginUpdate()
        _treeDimAudit.Nodes.Clear()
        Dim root = _treeDimAudit.Nodes.Add("DFT: " & Path.GetFileName(snapshot.DftPath))
        For Each sh In snapshot.Sheets
            Dim shNode = root.Nodes.Add("Sheet " & sh.SheetIndex & ": " & sh.SheetName)
            For Each v In sh.DrawingViews
                Dim vNode = shNode.Nodes.Add("DrawingView " & v.ViewIndex & ": " & v.ViewName)
                Dim directNode = vNode.Nodes.Add("Entidades directas (" & v.DirectEntities.Count & ")")
                For Each ent In v.DirectEntities.Take(300)
                    directNode.Nodes.Add(ent.EntityKind & " #" & ent.EntityIndex & " " & ent.OrientationClass)
                Next
                For Each mm In v.ModelMembers
                    AddModelMemberNode(vNode, mm)
                Next
            Next
        Next
        root.Expand()
        _treeDimAudit.EndUpdate()
    End Sub

    Private Sub AddModelMemberNode(parent As TreeNode, mm As DVModelMemberInfo)
        Dim node = parent.Nodes.Add("ModelMember: " & If(String.IsNullOrWhiteSpace(mm.ComponentName), mm.FileName, mm.ComponentName) & " (" & mm.Entities.Count & ")")
        For Each ent In mm.Entities.Take(300)
            node.Nodes.Add(ent.EntityKind & " #" & ent.EntityIndex & " " & ent.OrientationClass)
        Next
        For Each child In mm.ChildModelMembers
            AddModelMemberNode(node, child)
        Next
    End Sub

    Private Sub BindDimensionAuditGrid(snapshot As DVGeometrySnapshot)
        _dgvDimAuditEntities.Rows.Clear()
        For Each e In snapshot.AllEntities()
            _dgvDimAuditEntities.Rows.Add(
                e.SheetName,
                e.ViewName,
                e.ModelMemberName,
                e.EntityKind,
                e.EntityIndex,
                e.OrientationClass,
                BuildEntitySizeText(e),
                If(e.ReferencePoints Is Nothing, 0, e.ReferencePoints.Count),
                e.ReferenceExists,
                e.ReferenceKeyExists,
                e.ErrorCount)
        Next
    End Sub

    Private Function BuildEntitySizeText(e As DVEntityInfo) As String
        If e Is Nothing OrElse e.RawProperties Is Nothing Then Return ""
        Dim parts As New List(Of String)()
        For Each key In {"Length", "Radius", "Diameter"}
            If e.RawProperties.ContainsKey(key) Then parts.Add(key & "=" & e.RawProperties(key))
        Next
        Return String.Join(" | ", parts)
    End Function

    Private Sub SetDimensionAuditStatus(statusText As String)
        If _lblDimAuditStatus IsNot Nothing Then _lblDimAuditStatus.Text = "Estado: " & statusText
        Try
            UpdateStatus("Ensayos de Dimensioning — " & statusText)
        Catch
        End Try
    End Sub
End Class
