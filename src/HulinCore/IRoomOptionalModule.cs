namespace HulinLab
{
    // Implement on an optional local.hulin.* plugin. Suspend must remove gameplay
    // patches synchronously. Resume must also undo a partially failed suspension.
    public interface IRoomOptionalModule
    {
        void SuspendForRoom();
        void ResumeAfterRoom();
    }
}
