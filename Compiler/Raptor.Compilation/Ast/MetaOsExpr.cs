using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.CodeGen.Abstractions;
using Raptor.Compilation.Modules;

namespace Raptor.Compilation.Ast
{
    public class MetaOsExpr : IExpr
    {
        private readonly BuildState _buildState;

        public MetaOsExpr(BuildState buildState)
        {
            _buildState = buildState;
        }

        public ICodeGen Analyse(AnalysisContext context, bool forStore)
        {
            OperatingSystemKind os = context.Platform.OperatingSystem;
            Struct? osType = context.ModuleContext.BaseModule().GetStruct("OperatingSystem", null, context.ModuleContext)
                ?? throw new CompilerException("OperatingSystem enum not found.");

            return new EnumInitCodeGen(
                osType.Type,
                os.ToString(),
                [],
                Guid.NewGuid().ToString(),
                _buildState);
        }
    }
}
