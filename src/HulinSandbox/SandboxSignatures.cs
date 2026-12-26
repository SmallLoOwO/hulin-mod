namespace HulinLab
{
    // The game methods the integration plugin patches. No references to the game assembly, so the
    // offline tests and the fixture can read them too. A game update that moves any of these makes
    // the integration refuse to start.
    public static class SandboxSignatures
    {
        // Guest isolation alone: enough to keep the main account out of reach.
        public static readonly string[] Guest = {
            "System.Boolean Backrooms.CloudApi::get_Offline()",
            "System.Void Backrooms.BackroomsGame::ParseCommandLine()",
            "System.Void Backrooms.BackroomsGame::StartGuest()",
            "System.Boolean Backrooms.BackroomsGame::get_Guest()",
            "System.Void Backrooms.BackroomsGame::LeaveGuest()",
            "System.Void Backrooms.BackroomsGame::DeleteCrashSave()",
            "Backrooms.Profile Backrooms.Profile::Guest(Backrooms.Profile)",
        };

        // The IP room on top of that.
        public static readonly string[] Lan = {
            "System.Void Backrooms.BackroomsGame::Join(System.String,System.String,System.UInt16)",
            "System.Void Backrooms.BackroomsGame::Leave()",
            "System.Void Backrooms.BackroomsGame::StartJoining(System.String)",
            "System.Void Backrooms.BackroomsGame::RegisterHandlers()",
            "System.Void Backrooms.BackroomsGame::OnClientConnected(System.UInt64)",
            "System.Void Backrooms.BackroomsGame::Update()",
            "System.Void Backrooms.BackroomsGame::ApproveConnection(Unity.Netcode.NetworkManager/ConnectionApprovalRequest,Unity.Netcode.NetworkManager/ConnectionApprovalResponse)",
            "System.Void Backrooms.GameUI::ShowMenu(System.String,System.Boolean)",
            "System.Void Backrooms.UIKit::Style(UnityEngine.UI.Button,System.Boolean,System.Boolean)",
        };
    }
}
