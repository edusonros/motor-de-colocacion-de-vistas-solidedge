Option Strict Off

Imports System.Collections.Generic
Imports System.Globalization
Imports SolidEdgeDraft

''' <summary>
''' Contrato aislado para colocar cotas en vistas de pliego. Un solo <see cref="IDrawingViewAutoDimensioningMotor"/>
''' se ejecuta por pasada; la factoría elige implementación según <see cref="AutoDimensioningMotorKind"/>.
''' </summary>
Friend Interface IDrawingViewAutoDimensioningMotor
    Sub Run(
        draft As DraftDocument,
        mainView As DrawingView,
        log As DimensionLogger,
        appLogger As Logger,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D))
End Interface

Friend NotInheritable Class DrawingViewAutoDimensioningMotorFactory
    Private Sub New()
    End Sub

    Friend Shared Function Create(kind As AutoDimensioningMotorKind) As IDrawingViewAutoDimensioningMotor
        Select Case kind
            Case AutoDimensioningMotorKind.LegacyV02IsolatedCopy
                Return LegacyV02IsolatedDrawingViewAutoDimensioningMotor.Instance
            Case AutoDimensioningMotorKind.AlternatePlugIn
                Return AlternatePlugInDrawingViewAutoDimensioningMotor.Instance
            Case Else
                Return MainPipelineDrawingViewAutoDimensioningMotor.Instance
        End Select
    End Function
End Class

Friend NotInheritable Class MainPipelineDrawingViewAutoDimensioningMotor
    Implements IDrawingViewAutoDimensioningMotor

    Friend Shared ReadOnly Instance As New MainPipelineDrawingViewAutoDimensioningMotor()

    Private Sub New()
    End Sub

    Public Sub Run(
        draft As DraftDocument,
        mainView As DrawingView,
        log As DimensionLogger,
        appLogger As Logger,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D)) Implements IDrawingViewAutoDimensioningMotor.Run
        UniqueDvAutoDimensioningEngine.Run(draft, log, appLogger, norm, protectedZones)
    End Sub
End Class

Friend NotInheritable Class LegacyV02IsolatedDrawingViewAutoDimensioningMotor
    Implements IDrawingViewAutoDimensioningMotor

    Friend Shared ReadOnly Instance As New LegacyV02IsolatedDrawingViewAutoDimensioningMotor()

    Private Sub New()
    End Sub

    Public Sub Run(
        draft As DraftDocument,
        mainView As DrawingView,
        log As DimensionLogger,
        appLogger As Logger,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D)) Implements IDrawingViewAutoDimensioningMotor.Run
        LegacyV02DimensionMotorBridge.Run(draft, appLogger, norm, protectedZones)
    End Sub
End Class

''' <summary>
''' Motor alternativo V3: acotacion por intencion de fabricacion.
''' No invoca <see cref="UniqueDvAutoDimensioningEngine"/> ni el barrido masivo del pipeline principal.
''' </summary>
Friend NotInheritable Class AlternatePlugInDrawingViewAutoDimensioningMotor
    Implements IDrawingViewAutoDimensioningMotor

    Friend Shared ReadOnly Instance As New AlternatePlugInDrawingViewAutoDimensioningMotor()

    Private Sub New()
    End Sub

    Public Sub Run(
        draft As DraftDocument,
        mainView As DrawingView,
        log As DimensionLogger,
        appLogger As Logger,
        norm As DimensioningNormConfig,
        protectedZones As IList(Of ProtectedZone2D)) Implements IDrawingViewAutoDimensioningMotor.Run
        appLogger?.Log("[DIM][ALT_PLUGIN] Ejecutando motor V3 por intencion (sin UniqueDv principal).")
        IntentDimensioningV3Engine.Run(draft, log, appLogger, norm, protectedZones)
    End Sub
End Class
