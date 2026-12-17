using Blish_HUD.Modules;
using System.ComponentModel.Composition;

namespace entrhopi.CornerIconManager
{
    [Export(typeof(Blish_HUD.Modules.Module))]
    public class Module : Blish_HUD.Modules.Module
    {
        [ImportingConstructor]
        public Module([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }
    }
}
