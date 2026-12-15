namespace MiraesChronicle.Core
{
    /// <summary>
    /// ゲームの版（PROPOSAL_v0.7 §9.3）。タイトル表記・PlayerSettings.bundleVersion・CHANGELOG の最新の節はこの値にそろえる。
    /// const は参照側のアセンブリに埋め込まれるので、変えたら参照しているアセンブリも作り直すこと（Unity では自動）。
    /// </summary>
    public static class GameVersion
    {
        public const string Number = "1.3.1";
        public const string Label = "v1.3";
    }
}
