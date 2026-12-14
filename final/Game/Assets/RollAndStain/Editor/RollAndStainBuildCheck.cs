using UnityEditor.Build;
using UnityEditor.Build.Reporting;

sealed class RollAndStainBuildCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) => LabCampaignBuilder.ValidateBuildScenes();
}
