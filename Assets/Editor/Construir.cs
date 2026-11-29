using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds desde la línea de comandos (sin abrir el editor):
///   Unity -batchmode -quit -projectPath . -executeMethod Construir.Android
///   Unity -batchmode -quit -projectPath . -executeMethod Construir.Web
/// Usa las escenas de Build Settings y los ajustes guardados del proyecto.
/// </summary>
public static class Construir
{
    static string[] Escenas() { return EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(); }

    static void Hacer(BuildTarget destino, string ruta)
    {
        PrepararShaders(destino);
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = Escenas(), target = destino, locationPathName = ruta });
        Debug.Log("[Construir] " + destino + ": " + r.summary.result + " (" + r.summary.totalErrors + " errores) -> " + ruta);
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>URP decide qué variantes de shader quitar con datos que calcula al cambiar de plataforma. Si se
    /// compila justo después del cambio, a veces usa los datos viejos y quita TODAS las variantes de UberPost
    /// (post-procesado): la imagen 3D nunca llega a la pantalla y se ve negro (pasó en WebGL v1.5/1.6 y en el
    /// primer APK). Por eso: cambiar de plataforma primero y recalcular (GatherShaderFeatures) antes del build.</summary>
    static void PrepararShaders(BuildTarget destino)
    {
        if (EditorUserBuildSettings.activeBuildTarget != destino)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(destino), destino);
        var tipo = System.Type.GetType("UnityEditor.Rendering.Universal.ShaderBuildPreprocessor, Unity.RenderPipelines.Universal.Editor");
        var m = tipo != null ? tipo.GetMethod("GatherShaderFeatures", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, System.Type.EmptyTypes, null) : null;
        if (m != null) m.Invoke(null, null);
        else Debug.LogWarning("[Construir] No encontré ShaderBuildPreprocessor.GatherShaderFeatures");
        AssetDatabase.SaveAssets();
        Debug.Log("[Construir] Shaders preparados para " + destino);
    }

    public static void Android() { Hacer(BuildTarget.Android, "Builds/Android/TurnoDeNoche.apk"); }

    /// <summary>Renderer móvil en Forward clásico (Forward+ dejaba la pantalla negra en algunos teléfonos) con
    /// 8 luces por objeto (antes 4: las luces parpadeaban). LucesCercanas sigue limitando las decorativas.</summary>
    public static void MovilForward()
    {
        var datos = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Mobile_Renderer.asset");
        var so = new SerializedObject(datos);
        so.FindProperty("m_RenderingMode").intValue = 0;
        so.ApplyModifiedPropertiesWithoutUndo();
        var rp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        rp.maxAdditionalLightsCount = 8;
        EditorUtility.SetDirty(datos); EditorUtility.SetDirty(rp);
        AssetDatabase.SaveAssets();
        Debug.Log("[Construir] Mobile_Renderer -> Forward, luces por objeto = " + rp.maxAdditionalLightsCount);
    }

    public static void AndroidForward() { MovilForward(); Android(); }
    public static void Web() { Hacer(BuildTarget.WebGL, "Builds/WebGL"); }
    public static void Linux() { Hacer(BuildTarget.StandaloneLinux64, "Builds/Linux/TurnoDeNoche.x86_64"); }
}
