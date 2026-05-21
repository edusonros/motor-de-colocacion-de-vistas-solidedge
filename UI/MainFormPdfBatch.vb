Option Strict Off

Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports SolidEdgeConstants
Imports SolidEdgeDraft

Partial Public Class MainForm
    Private btnConvertDftsToPdf As Button

    Private Sub MainFormPdfBatch_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        EnsureConvertDftsToPdfButton()
    End Sub

    Private Sub EnsureConvertDftsToPdfButton()
        If flowGenerateBar Is Nothing Then Return
        If btnConvertDftsToPdf Is Nothing Then
            btnConvertDftsToPdf = New Button With {
                .Name = "btnConvertDftsToPdf",
                .Text = "Convertir DFTs a PDF",
                .AutoSize = True,
                .MinimumSize = New Drawing.Size(180, 44),
                .Margin = New Padding(12, 0, 0, 0)
            }
            AddHandler btnConvertDftsToPdf.Click, AddressOf btnConvertDftsToPdf_Click
        End If
        If btnConvertDftsToPdf.Parent IsNot flowGenerateBar Then
            If btnConvertDftsToPdf.Parent IsNot Nothing Then btnConvertDftsToPdf.Parent.Controls.Remove(btnConvertDftsToPdf)
            flowGenerateBar.Controls.Add(btnConvertDftsToPdf)
        End If
        btnConvertDftsToPdf.Visible = True
        btnConvertDftsToPdf.Enabled = True
    End Sub

    Private Async Sub btnConvertDftsToPdf_Click(sender As Object, e As EventArgs)
        Dim folderPath As String = ""
        Using fbd As New FolderBrowserDialog()
            fbd.Description = "Selecciona la carpeta que contiene los DFT a convertir a PDF"
            fbd.ShowNewFolderButton = False
            If fbd.ShowDialog(Me) <> DialogResult.OK Then Return
            folderPath = fbd.SelectedPath
        End Using

        If String.IsNullOrWhiteSpace(folderPath) Then Return
        btnConvertDftsToPdf.Enabled = False
        PostPdfBatchStatus("Preparando conversión PDF...")
        Try
            Await StaComInvoker.Run(Function()
                                        ConvertAllDftsInFolderToPdf(folderPath)
                                        Return True
                                    End Function).ConfigureAwait(True)
        Catch ex As Exception
            _logger.Log("[PDF][ERROR] file=(batch) message=" & OneLinePdf(ex.Message))
            MessageBox.Show(ex.Message, "Convertir DFTs a PDF", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            btnConvertDftsToPdf.Enabled = True
        End Try
    End Sub

    Private Sub ConvertAllDftsInFolderToPdf(folderPath As String)
        Dim sw As Stopwatch = Stopwatch.StartNew()
        _logger.Log("[PDF][BATCH][ENTER] folder=" & folderPath)
        If String.IsNullOrWhiteSpace(folderPath) OrElse Not Directory.Exists(folderPath) Then
            _logger.Log("[PDF][ERROR] file=(folder) message=Carpeta no válida")
            _logger.Log("[PDF][BATCH][EXIT]")
            Return
        End If

        Dim dftFiles As String() = Directory.GetFiles(folderPath, "*.dft", SearchOption.TopDirectoryOnly).
            OrderBy(Function(p) p, StringComparer.OrdinalIgnoreCase).
            ToArray()
        _logger.Log("[PDF][BATCH][FOUND] count=" & dftFiles.Length.ToString(CultureInfo.InvariantCulture))

        Dim outFolder As String = Path.Combine(folderPath, "OUT_PDF")
        Try
            Directory.CreateDirectory(outFolder)
            _logger.Log("[PDF][OUTPUT] folder=" & outFolder)
        Catch ex As Exception
            _logger.Log("[PDF][ERROR] file=(OUT_PDF) message=" & OneLinePdf(ex.Message))
            _logger.Log("[PDF][BATCH][EXIT]")
            Return
        End Try

        If dftFiles.Length = 0 Then
            _logger.Log("[PDF][SUMMARY] total=0 ok=0 fail=0")
            _logger.Log("[PDF][TIME] seconds=" & sw.Elapsed.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture))
            _logger.Log("[PDF][BATCH][EXIT]")
            PostPdfBatchStatus("No se encontraron DFT en la carpeta.")
            Return
        End If

        Dim app As SolidEdgeFramework.Application = Nothing
        Dim createdApp As Boolean = False
        Dim previousVisible As Boolean = False
        Dim hadPreviousVisible As Boolean = False
        Dim ok As Integer = 0
        Dim fail As Integer = 0

        Try
            OleMessageFilter.Register()
            _logger.Log("[PDF][APP][CONNECT][TRY]")
            Try
                app = CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
                _logger.Log("[PDF][APP][CONNECT][OK] mode=existing")
            Catch
                Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                app = CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
                createdApp = True
                _logger.Log("[PDF][APP][CONNECT][OK] mode=new")
            End Try

            Try
                previousVisible = CBool(app.Visible)
                hadPreviousVisible = True
            Catch
            End Try
            Try
                app.Visible = False
                _logger.Log("[PDF][APP][VISIBLE] value=False")
            Catch ex As Exception
                _logger.Log("[PDF][OPTIONS][WARN] message=No se pudo ocultar Solid Edge: " & OneLinePdf(ex.Message))
            End Try
            Try
                app.DisplayAlerts = False
                _logger.Log("[PDF][APP][ALERTS] value=False")
            Catch ex As Exception
                _logger.Log("[PDF][OPTIONS][WARN] message=No se pudo desactivar DisplayAlerts: " & OneLinePdf(ex.Message))
            End Try

            For i As Integer = 0 To dftFiles.Length - 1
                Dim dftPath As String = dftFiles(i)
                Dim pdfPath As String = Path.Combine(outFolder, Path.GetFileNameWithoutExtension(dftPath) & ".pdf")
                PostPdfBatchStatus("Convirtiendo " & (i + 1).ToString(CultureInfo.InvariantCulture) &
                                   "/" & dftFiles.Length.ToString(CultureInfo.InvariantCulture) & ": " & Path.GetFileName(dftPath))
                Try
                    If File.Exists(pdfPath) Then
                        _logger.Log("[PDF][OVERWRITE] pdf=" & pdfPath)
                        Try
                            File.Delete(pdfPath)
                        Catch exDel As Exception
                            Throw New IOException("No se pudo sobrescribir PDF existente: " & exDel.Message, exDel)
                        End Try
                    End If

                    If ExportDraftToPdf(app, dftPath, pdfPath) Then
                        ok += 1
                    Else
                        fail += 1
                    End If
                Catch exFile As Exception
                    fail += 1
                    _logger.Log("[PDF][ERROR] file=" & dftPath & " message=" & OneLinePdf(exFile.Message))
                End Try
                Try
                    Windows.Forms.Application.DoEvents()
                Catch
                End Try
            Next
        Catch ex As Exception
            _logger.Log("[PDF][ERROR] file=(batch) message=" & OneLinePdf(ex.Message))
            Throw
        Finally
            Try
                If app IsNot Nothing Then
                    app.DisplayAlerts = True
                    _logger.Log("[PDF][APP][ALERTS] value=True")
                End If
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso hadPreviousVisible AndAlso Not createdApp Then
                    app.Visible = previousVisible
                    _logger.Log("[PDF][APP][VISIBLE][RESTORE] value=" & previousVisible.ToString(CultureInfo.InvariantCulture))
                End If
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso createdApp Then app.Quit()
            Catch
            End Try
            Try
                If app IsNot Nothing AndAlso Marshal.IsComObject(app) Then Marshal.ReleaseComObject(app)
            Catch
            End Try
            Try : OleMessageFilter.Revoke() : Catch : End Try
            sw.Stop()
            _logger.Log("[PDF][SUMMARY] total=" & dftFiles.Length.ToString(CultureInfo.InvariantCulture) &
                        " ok=" & ok.ToString(CultureInfo.InvariantCulture) &
                        " fail=" & fail.ToString(CultureInfo.InvariantCulture))
            _logger.Log("[PDF][TIME] seconds=" & sw.Elapsed.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture))
            _logger.Log("[PDF][BATCH][EXIT]")
            PostPdfBatchStatus("Conversión PDF finalizada: " & ok.ToString(CultureInfo.InvariantCulture) &
                               " OK, " & fail.ToString(CultureInfo.InvariantCulture) & " error(es)")
        End Try
    End Sub

    Private Function ExportDraftToPdf(
        app As SolidEdgeFramework.Application,
        dftPath As String,
        pdfPath As String
    ) As Boolean

        Dim draft As DraftDocument = Nothing
        Try
            _logger.Log("[PDF][OPEN][TRY] path=" & dftPath)
            draft = TryCast(app.Documents.Open(dftPath), DraftDocument)
            If draft Is Nothing Then Throw New InvalidCastException("El documento abierto no es DraftDocument.")
            _logger.Log("[PDF][OPEN][OK] path=" & dftPath)

            ConfigurePdfAllSheets(app)

            _logger.Log("[PDF][SAVEAS][TRY] pdf=" & pdfPath)
            Dim firstEx As Exception = Nothing
            Try
                draft.SaveAs(pdfPath, Nothing, False)
            Catch ex As Exception
                firstEx = ex
            End Try

            If Not File.Exists(pdfPath) Then
                Try
                    draft.SaveAs(pdfPath)
                Catch ex2 As Exception
                    If firstEx Is Nothing Then firstEx = ex2
                End Try
            End If

            If Not File.Exists(pdfPath) Then
                If firstEx IsNot Nothing Then Throw firstEx
                Throw New IOException("SaveAs no generó el PDF.")
            End If

            _logger.Log("[PDF][SAVEAS][OK] pdf=" & pdfPath)
            Return True
        Catch ex As Exception
            _logger.Log("[PDF][ERROR] file=" & dftPath & " message=" & OneLinePdf(ex.Message))
            Return False
        Finally
            Try
                If draft IsNot Nothing Then
                    draft.Close(False)
                    _logger.Log("[PDF][CLOSE][OK] path=" & dftPath)
                End If
            Catch exClose As Exception
                _logger.Log("[PDF][ERROR] file=" & dftPath & " message=Error al cerrar DFT: " & OneLinePdf(exClose.Message))
            End Try
            Try
                If draft IsNot Nothing AndAlso Marshal.IsComObject(draft) Then Marshal.ReleaseComObject(draft)
            Catch
            End Try
        End Try
    End Function

    Private Sub ConfigurePdfAllSheets(app As SolidEdgeFramework.Application)
        _logger.Log("[PDF][OPTIONS][TRY] allSheets=True")
        Try
            CallByName(app, "SetGlobalParameter", CallType.Method,
                       ApplicationGlobalConstants.seApplicationGlobalDraftSaveAsPDFSheetOptions,
                       DraftSaveAsPDFSheetOptionsConstants.seDraftSaveAsPDFSheetOptionsConstantsAllSheets)
            _logger.Log("[PDF][OPTIONS][OK] allSheets=True")
        Catch ex As Exception
            _logger.Log("[PDF][OPTIONS][WARN] message=No se ha podido configurar AllSheets; se usa SaveAs PDF por defecto: " & OneLinePdf(ex.Message))
        End Try
    End Sub

    Private Sub PostPdfBatchStatus(text As String)
        Try
            If InvokeRequired Then
                BeginInvoke(New Action(Of String)(AddressOf PostPdfBatchStatus), text)
                Return
            End If
            UpdateStatus(text)
        Catch
        End Try
    End Sub

    Private Shared Function OneLinePdf(value As String) As String
        Return If(value, "").Replace(vbCr, " ").Replace(vbLf, " ")
    End Function
End Class
