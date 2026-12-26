using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace HulinLab
{
    // The player must opt in at build time. A command-line switch alone cannot
    // change the storage or service configuration of an installed game.
    public static class StartupCheck
    {
        public static bool ReadsDeviceProfile(string path)
        {
            using var module = ModuleDefinition.ReadModule(path);
            return ReadsDeviceProfile(module);
        }

        internal static bool IsTestIdentity(string company, string product) =>
            company == "HulinLabTestsX" && product == "HulinFixture";

        // The Steam build. It carries the same company and product name as the legacy build, so the
        // signature check is what tells them apart, not this.
        internal static bool IsSteamIdentity(string company, string product) =>
            company == "DefaultCompany" && product == "BackroomsRPG";

        public static bool IsOfflineHost(string assembly, string company, string product, string storage)
        {
            if (!IsTestIdentity(company, product) ||
                !Path.IsPathRooted(storage) || Path.GetFileName(storage) != product ||
                Path.GetFileName(Path.GetDirectoryName(storage)) != company) return false;
            using var module = ModuleDefinition.ReadModule(assembly);
            return module.Assembly.Name.Name == "Assembly-CSharp" &&
                module.Assembly.CustomAttributes.Any(a =>
                    a.AttributeType.FullName == "System.Reflection.AssemblyMetadataAttribute" &&
                    a.ConstructorArguments.Count == 2 &&
                    (string)a.ConstructorArguments[0].Value == "Hulin.OfflineHost" &&
                    (string)a.ConstructorArguments[1].Value == "synthetic-v1") &&
                !ReadsDeviceProfile(module);
        }

        static bool ReadsDeviceProfile(ModuleDefinition module)
        {
            var awake = module.GetType("Backrooms.BackroomsGame").Methods.Single(m =>
                m.FullName == "System.Void Backrooms.BackroomsGame::Awake()" && m.HasBody);
            return awake.Body.Instructions.Any(i =>
                (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt) &&
                i.Operand is MethodReference method && method.DeclaringType.FullName == "Backrooms.Profile" &&
                method.Name == "Load");
        }
    }
}
