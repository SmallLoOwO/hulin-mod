using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace HulinLab
{
    // Shared by the offline check and the in-game loader. Never runs game code.
    public static class GameApi
    {
        public const string Id = "local.hulin.core";
        public const string Version = "0.2.1";
        public const string Process = "BackroomsRPG.exe";
        public static bool Ready { get; internal set; }

        // Signatures every feature module can rely on without checking them itself.
        static readonly string[] Core = {
            "System.Void Backrooms.BackroomsGame::Awake()",
            "System.Void Backrooms.GameUI::BuildPlaygroundButtons(UnityEngine.RectTransform)",
            "System.Void Backrooms.GameServer::PgBeginRun()",
            "System.Boolean Backrooms.GameServer::PgPath(Backrooms.GameServer/Choice)",
            "System.Void Backrooms.GameServer::PgStartFight(Backrooms.GameServer/PgNode,System.Boolean)",
            "System.Void Backrooms.GameServer::PgStartBoss()",
            "System.Void Backrooms.GameServer::PgCombatEnd(System.Boolean)"
        };

        public static string[] Check(string assemblyPath) => Check(assemblyPath, Core);

        // Feature modules pass the signatures they patch, so a game update disables them instead of
        // letting them patch a method that moved or changed. Static methods and property getters count.
        public static string[] Check(string assemblyPath, IEnumerable<string> expected)
        {
            using var module = ModuleDefinition.ReadModule(assemblyPath);
            if (module.Assembly.Name.Name != "Assembly-CSharp")
                throw new InvalidDataException("Expected Assembly-CSharp");
            var found = module.Types.Where(t => t.Namespace == "Backrooms")
                .SelectMany(t => t.Methods).Where(m => m.HasBody)
                .Select(m => m.FullName);
            return expected.Except(found).ToArray();
        }
    }
}
