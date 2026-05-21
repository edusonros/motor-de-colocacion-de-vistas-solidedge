Option Strict Off

''' <summary>Elemento de tornillería o pieza comercial detectada en el ensamblaje.</summary>
Public Class AssemblyHardwareItem
    ''' <summary>Tornillo, Tuerca, Arandela o Elemento comercial.</summary>
    Public Property Category As String = ""
    Public Property FilePath As String = ""
    Public Property FileName As String = ""
    Public Property FileNameNoExt As String = ""
    Public Property Kind As String = ""
    Public Property Quantity As Integer = 1
    ''' <summary>Especificación extraída del nombre (p. ej. M8x20, ISO4017).</summary>
    Public Property SizeSpec As String = ""
    Public Property Notes As String = ""
End Class
