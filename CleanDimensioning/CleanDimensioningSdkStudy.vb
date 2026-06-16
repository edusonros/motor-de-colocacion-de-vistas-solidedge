Option Strict Off

Imports System.Globalization
Imports System.IO
Imports System.Text

Namespace CleanDimensioning

    Public NotInheritable Class CleanDimensioningSdkStudy
        Private Sub New()
        End Sub

        Public Shared Function WriteMethodMatrix(outputFolder As String, log As Action(Of String)) As String
            If String.IsNullOrWhiteSpace(outputFolder) Then outputFolder = Environment.CurrentDirectory
            If Not Directory.Exists(outputFolder) Then Directory.CreateDirectory(outputFolder)

            Dim path As String = System.IO.Path.Combine(outputFolder, "sdk_dimensioning_method_matrix.txt")
            Dim sb As New StringBuilder()
            sb.AppendLine("Método SDK | HTML | Firma | Sirve para | Acepta DVLine2d | Acepta DVCircle2d | Acepta Reference | Usa keypoints | Usa tangencia | Sirve para raw/sheet | Riesgos | Recomendación")
            Append(sb, "AddDistanceBetweenObjects",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDistanceBetweenObjects.html",
                   "Dimensions.AddDistanceBetweenObjects(Object1, x1, y1, z1, keyPoint1, Object2, x2, y2, z2, keyPoint2)",
                   "Distancias entre centros, línea-centro, cadena de posiciones y exterior-exterior cuando no hay línea total real",
                   "Sí, preferiblemente Reference", "Sí, preferiblemente Reference", "Sí", "Sí", "No explícita", "Puntos de proximidad en coordenadas compatibles con la vista/hoja",
                   "En totales entre paralelas puede devolver la dimensión perpendicular equivocada; validar Dimension.Value y Dimension.Range",
                   "Principal para cadenas y posiciones. No usar como primera opción para totales si existe borde real.")
            Append(sb, "AddDistanceBetweenObjectsEX",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDistanceBetweenObjectsEX.html",
                   "Dimensions.AddDistanceBetweenObjectsEX(Object1, x1, y1, z1, keyPoint1, tangent1, Object2, x2, y2, z2, keyPoint2, tangent2)",
                   "Distancias con control explícito de tangencia",
                   "Sí", "Sí", "Sí", "Sí", "Sí", "Puntos de proximidad en coordenadas compatibles",
                   "Más parámetros; conviene usarlo solo cuando AddDistanceBetweenObjects no da el punto esperado",
                   "Fallback inmediato para líneas/círculos cuando se necesite tangencia.")
            Append(sb, "AddCircularDiameter",
                   "SolidEdgeFrameworkSupport~Dimensions~AddCircularDiameter.html",
                   "Dimensions.AddCircularDiameter(Object)",
                   "Diámetro de círculo/arco circular",
                   "No", "Sí", "Sí", "No", "No", "No depende de raw/sheet para seleccionar, la colocación se ajusta después",
                   "Comprobar que DVCircle2d.Reference se acepta; fallback al objeto DV",
                   "Método principal para agujeros.")
            Append(sb, "AddRadialDiameter",
                   "SolidEdgeFrameworkSupport~Dimensions~AddRadialDiameter.html",
                   "Dimensions.AddRadialDiameter(Object, x, y, z)",
                   "Diámetro radial de arco/círculo",
                   "No", "Sí", "Sí", "No", "No", "Usa punto de colocación/proximidad",
                   "Puede producir representación radial distinta a diámetro circular",
                   "Fallback para diámetros si AddCircularDiameter falla.")
            Append(sb, "AddRadius",
                   "SolidEdgeFrameworkSupport~Dimensions~AddRadius.html",
                   "Dimensions.AddRadius(Object, x, y, z)",
                   "Radios de arcos",
                   "No", "Puede, si la entidad lo soporta", "Sí", "No", "No", "Usa punto de colocación/proximidad",
                   "No sirve para agujero si se quiere diámetro UNE",
                   "Método principal para radios, no para agujeros pasantes.")
            Append(sb, "AddLength",
                   "SolidEdgeFrameworkSupport~Dimensions~AddLength.html",
                   "Dimensions.AddLength(Object)",
                   "Longitud real de línea/arco/curva",
                   "Sí", "No", "Sí", "No", "No", "No requiere puntos",
                   "Solo sirve si existe una línea real completa del contorno; requiere TrackDistance y Range para sacarla fuera",
                   "Principal para totales de contorno cuando el estudio detecta borde exterior real.")
            Append(sb, "AddDistanceIntersectionToIntersection",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDistanceIntersectionToIntersection.html",
                   "Dimensions.AddDistanceIntersectionToIntersection(Obj1, pt1, Obj2, pt2, Obj3, pt3, Obj4, pt4)",
                   "Distancia entre dos esquinas/intersecciones sin crear relación auxiliar",
                   "Sí", "Limitado", "Sí", "Implícito por proximidad", "No", "Puntos de proximidad en los objetos",
                   "Complejo de parametrizar y validar; puede elegir intersección equivocada",
                   "LAB controlado para esquinas cuando no hay referencias directas.")
            Append(sb, "AddDistanceIntersectionToObject",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDistanceIntersectionToObject.html",
                   "Dimensions.AddDistanceIntersectionToObject(Obj1, pt1, Obj2, pt2, Obj3, pt3, keyPoint3)",
                   "Esquina a objeto",
                   "Sí", "Sí", "Sí", "Sí en objeto final", "No", "Puntos de proximidad en objetos",
                   "Riesgo de esquina equivocada si hay geometría cercana",
                   "LAB/fallback avanzado.")
            Append(sb, "AddDistanceObjectToIntersection",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDistanceObjectToIntersection.html",
                   "Dimensions.AddDistanceObjectToIntersection(Obj1, pt1, keyPoint1, Obj2, pt2, Obj3, pt3)",
                   "Objeto a esquina",
                   "Sí", "Sí", "Sí", "Sí en objeto inicial", "No", "Puntos de proximidad en objetos",
                   "Misma ambigüedad que las intersecciones",
                   "LAB/fallback avanzado.")
            Append(sb, "AddCoordinateOriginEx",
                   "SolidEdgeFrameworkSupport~Dimensions~AddCoordinateOriginEx.html",
                   "Dimensions.AddCoordinateOriginEx(Object, x, y, z, keyPoint)",
                   "Origen común de cotas por coordenadas",
                   "Sí", "Sí", "Sí", "Sí", "No", "Proximidad/origen según referencia",
                   "Cambia filosofía del plano; requiere decisión de norma",
                   "LAB para patrones densos.")
            Append(sb, "AddCoordinateEx",
                   "SolidEdgeFrameworkSupport~Dimensions~AddCoordinateEx.html",
                   "Dimensions.AddCoordinateEx(Object, x, y, z, keyPoint)",
                   "Cotas por coordenadas desde origen común",
                   "Sí", "Sí", "Sí", "Sí", "No", "Proximidad según referencia",
                   "Requiere origen ya creado y control de alineación",
                   "LAB para patrones densos.")
            Append(sb, "AddAngleBetweenObjects",
                   "SolidEdgeFrameworkSupport~Dimensions~AddAngleBetweenObjects.html",
                   "Dimensions.AddAngleBetweenObjects(Object1, x1, y1, z1, Object2, x2, y2, z2)",
                   "Ángulo entre líneas/pliegues",
                   "Sí", "No", "Sí", "No", "No", "Puntos de proximidad",
                   "No prioritario en patrones rectangulares",
                   "Usar solo con líneas inclinadas reales.")
            Append(sb, "AddAngleBetween3Objects",
                   "SolidEdgeFrameworkSupport~Dimensions~AddAngleBetween3Objects.html",
                   "Dimensions.AddAngleBetween3Objects(Object1, Object2, Object3)",
                   "Ángulo definido por tres objetos",
                   "Sí", "No", "Sí", "No", "No", "Depende de geometría",
                   "Más opaco que AddAngleBetweenObjects",
                   "LAB avanzado.")
            Append(sb, "AddChamfer",
                   "SolidEdgeFrameworkSupport~Dimensions~AddChamfer.html",
                   "Dimensions.AddChamfer(Object1, Object2, ...)",
                   "Chaflanes",
                   "Sí", "No", "Sí", "No", "No", "Depende de objetos",
                   "Necesita detectar chaflán de forma fiable primero",
                   "Usar cuando el estudio marque dos líneas como chaflán.")
            Append(sb, "AddDimension",
                   "SolidEdgeFrameworkSupport~Dimensions~AddDimension.html",
                   "Dimensions.AddDimension(DimInitData)",
                   "Creación genérica avanzada",
                   "Potencialmente", "Potencialmente", "Potencialmente", "Según DimInitData", "Según DimInitData", "Según DimInitData",
                   "Muy opaco para primera versión; alto riesgo de cotas falsas",
                   "No usar en V1 salvo laboratorio aislado.")
            Append(sb, "AddDiscreteValue",
                   "SolidEdgeFrameworkSupport~Dimension~AddDiscreteValue.html",
                   "Dimension.AddDiscreteValue(Value)",
                   "Añadir valores discretos a una cota existente",
                   "No aplica", "No aplica", "No aplica", "No", "No", "No crea geometría",
                   "No crea cotas nuevas",
                   "No usar para creación.")
            Append(sb, "AddProjectionLineBreaks",
                   "SolidEdgeFrameworkSupport~Dimension~AddProjectionLineBreaks.html",
                   "Dimension.AddProjectionLineBreaks(...)",
                   "Cortes/roturas de líneas de proyección en una cota existente",
                   "No aplica", "No aplica", "No aplica", "No", "No", "No crea geometría",
                   "Solo limpieza visual posterior",
                   "Postproceso, no creación.")
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8)
            Try
                If log IsNot Nothing Then log("[CLEAN_DIM][SDK_MATRIX] path=" & path)
            Catch
            End Try
            Return path
        End Function

        Private Shared Sub Append(sb As StringBuilder,
                                  methodName As String,
                                  html As String,
                                  signature As String,
                                  serves As String,
                                  dvLine As String,
                                  dvCircle As String,
                                  acceptsRef As String,
                                  keypoints As String,
                                  tangent As String,
                                  rawSheet As String,
                                  risks As String,
                                  recommendation As String)
            sb.AppendLine(methodName & " | " & html & " | " & signature & " | " & serves & " | " & dvLine & " | " & dvCircle & " | " & acceptsRef & " | " & keypoints & " | " & tangent & " | " & rawSheet & " | " & risks & " | " & recommendation)
        End Sub
    End Class

End Namespace
