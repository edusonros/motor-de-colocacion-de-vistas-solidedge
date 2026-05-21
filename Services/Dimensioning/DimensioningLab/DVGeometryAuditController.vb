Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports SolidEdgeDraft
Imports SolidEdgeFramework

Namespace DimensioningLab

    Public Class DVGeometryAuditController
        Private ReadOnly _uiLog As Action(Of String)
        Private ReadOnly _auditLog As DVGeometryAuditLogger
        Private _draftDoc As DraftDocument
        Private _dftPath As String = ""
        Private _lastSnapshot As DVGeometrySnapshot

        Public Sub New(Optional uiLog As Action(Of String) = Nothing)
            _uiLog = uiLog
            _auditLog = New DVGeometryAuditLogger(_uiLog)
        End Sub

        Public ReadOnly Property DftPath As String
            Get
                Return _dftPath
            End Get
        End Property

        Public ReadOnly Property LastSnapshot As DVGeometrySnapshot
            Get
                Return _lastSnapshot
            End Get
        End Property

        Public Function LoadDft(path As String) As DraftDocument
            _auditLog.Log("[DIMTAB][LOAD_DFT][TRY] path=" & path)
            If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
                _auditLog.Log("[DIMTAB][LOAD_DFT][FAIL] reason=file_not_found")
                Throw New FileNotFoundException("No existe el DFT indicado.", path)
            End If
            If Not path.EndsWith(".dft", StringComparison.OrdinalIgnoreCase) Then
                _auditLog.Log("[DIMTAB][LOAD_DFT][FAIL] reason=not_dft")
                Throw New InvalidOperationException("El fichero seleccionado no es un DFT.")
            End If

            Try
                Dim app = GetOrCreateSolidEdgeApplication()
                Try
                    app.Visible = True
                Catch
                End Try

                Dim doc As Object = FindOpenDocumentByFullName(app, path)
                If doc Is Nothing Then
                    doc = app.Documents.Open(path)
                End If
                _draftDoc = TryCast(doc, DraftDocument)
                If _draftDoc Is Nothing Then
                    _auditLog.Log("[DIMTAB][LOAD_DFT][FAIL] reason=not_DraftDocument")
                    Throw New InvalidCastException("Solid Edge no devolvió un DraftDocument.")
                End If
                _dftPath = path
                _auditLog.Log("[DIMTAB][LOAD_DFT][OK] path=" & path)
                Return _draftDoc
            Catch ex As Exception
                _auditLog.LogCom("[DIMTAB][LOAD_DFT][FAIL]", "SolidEdge.Application", "Documents.Open", ex)
                Throw
            End Try
        End Function

        Public Function ExtractGeometry() As DVGeometrySnapshot
            _auditLog.Log("[DIMTAB][ENTER]")
            If String.IsNullOrWhiteSpace(_dftPath) Then Throw New InvalidOperationException("No hay DFT cargado.")
            ' Los RCW de Solid Edge no deben reutilizarse entre hilos STA: se reengancha el DFT en el mismo hilo del análisis.
            _draftDoc = Nothing
            LoadDft(_dftPath)

            Dim extractor As New DVGeometryExtractor(_auditLog)
            Dim snapshot = extractor.ExtractFromDraft(_draftDoc)
            snapshot.DftPath = If(String.IsNullOrWhiteSpace(snapshot.DftPath), _dftPath, snapshot.DftPath)
            Dim logFolder As String = GetLogsFolder()
            _auditLog.WriteArtifacts(snapshot, logFolder)
            _lastSnapshot = snapshot
            Return snapshot
        End Function

        Public Sub ExportLastSnapshotCsv()
            If _lastSnapshot Is Nothing Then Throw New InvalidOperationException("No hay snapshot para exportar.")
            Dim logger As New DVGeometryAuditLogger(_uiLog)
            logger.WriteArtifacts(_lastSnapshot, GetLogsFolder())
        End Sub

        Public Shared Function GetLogsFolder() As String
            Dim p = ResolveProjectLogsFolder()
            If Not Directory.Exists(p) Then Directory.CreateDirectory(p)
            Return p
        End Function

        Private Shared Function ResolveProjectLogsFolder() As String
            Dim baseDir As String = AppDomain.CurrentDomain.BaseDirectory
            Dim d As DirectoryInfo = New DirectoryInfo(baseDir)
            For depth As Integer = 0 To 16
                If d Is Nothing Then Exit For
                If File.Exists(Path.Combine(d.FullName, "Extraer_dft_dxf_flatdxf.vbproj")) Then
                    Return Path.Combine(d.FullName, "logs")
                End If
                d = d.Parent
            Next
            Return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "logs"))
        End Function

        Private Shared Function GetOrCreateSolidEdgeApplication() As SolidEdgeFramework.Application
            Try
                Return CType(Marshal.GetActiveObject("SolidEdge.Application"), SolidEdgeFramework.Application)
            Catch
                Dim t = Type.GetTypeFromProgID("SolidEdge.Application", throwOnError:=False)
                If t Is Nothing Then Throw New InvalidOperationException("Solid Edge no está registrado como SolidEdge.Application.")
                Return CType(Activator.CreateInstance(t), SolidEdgeFramework.Application)
            End Try
        End Function

        Private Shared Function FindOpenDocumentByFullName(app As SolidEdgeFramework.Application, path As String) As Object
            If app Is Nothing Then Return Nothing
            Try
                Dim docs As Object = app.Documents
                Dim count As Integer = Convert.ToInt32(CallByName(docs, "Count", CallType.Get), CultureInfo.InvariantCulture)
                Dim wanted As String = IO.Path.GetFullPath(path)
                For i As Integer = 1 To count
                    Dim d As Object = Nothing
                    Try : d = CallByName(docs, "Item", CallType.Method, i) : Catch : d = Nothing : End Try
                    If d Is Nothing Then Continue For
                    Dim full As String = ""
                    Try : full = Convert.ToString(CallByName(d, "FullName", CallType.Get), CultureInfo.InvariantCulture) : Catch : full = "" : End Try
                    If Not String.IsNullOrWhiteSpace(full) AndAlso
                       String.Equals(IO.Path.GetFullPath(full), wanted, StringComparison.OrdinalIgnoreCase) Then
                        Return d
                    End If
                Next
            Catch
            End Try
            Return Nothing
        End Function
    End Class

End Namespace
