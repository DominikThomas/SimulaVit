using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class CoastalAuditReplayStage : PreviewSceneStage
{
    internal Scene preparedScene;
    internal string title;
    internal PlanetGenerator planet;

    protected override bool OnOpenStage()
    {
        if (!preparedScene.IsValid() || !base.OnOpenStage()) return false;
        EditorSceneManager.ClosePreviewScene(scene);
        scene = preparedScene;
        return true;
    }

    protected override GUIContent CreateHeaderContent() => new GUIContent(title);

    protected override void OnCloseStage()
    {
        try { if (planet != null) planet.ReleaseCoastalCampaignPreview(); }
        finally { base.OnCloseStage(); }
    }
}
