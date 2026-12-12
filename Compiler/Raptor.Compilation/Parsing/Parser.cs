using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;
using System.Text;

namespace Raptor.Compilation.Parsing;

public class Parser
{
    private readonly StateLexer _lexer;
    private readonly OutputType _outputType;
    private readonly bool _fromLibrary;
    private readonly Primitives _primitives;
    private readonly string _packageName;
    private readonly CompileOptions _compileOptions;

    public Parser(
        StateLexer lexer,
        OutputType outputType,
        bool fromLibrary,
        Primitives primitives,
        string packageName,
        CompileOptions compileOptions)
    {
        _lexer = lexer;
        _outputType = outputType;
        _fromLibrary = fromLibrary;
        _primitives = primitives;
        _packageName = packageName;
        _compileOptions = compileOptions;
    }

    public FileAst ParseTopLevel(ModuleRegistry moduleRegistry)
    {
        string moduleName = ParseModuleDeclaration();

        var moduleContext = new ModuleContext(
            moduleRegistry.Get(moduleName, true),
            moduleRegistry,
            new ConstraintProvider());
        ParseUsings(moduleContext);

        var ast = new List<ITopLevelExpr>();
        while (_lexer.HasNext())
        {
            _lexer.Next();

            var topLevelExpr = ParseTopLevel();
            if (topLevelExpr != null)
            {
                ast.Add(topLevelExpr);
            }
        }

        return new FileAst(_lexer.File, moduleContext, ast.ToArray());
    }

    private string ParseModuleDeclaration()
    {
        LexerState state = _lexer.Next();
        if (state.Token != Tokens.Module)
        {
            _lexer.GetBuildState().Add(LogRepo.MissingModuleDeclaration, "Expected module declaration at the beginning of the file.");
            _lexer.Back();
            return Guid.NewGuid().ToString();
        }

        state = ValidateToken(_lexer.Next(), Tokens.Identifier);
        string moduleName = ParseModuleName();

        if (moduleName == "Main" && _outputType == OutputType.Lib)
        {
            _lexer.GetBuildState().Add(LogRepo.MainModuleInLibrary, "Module name 'Main' is not allowed for libraries.");
        }

        if(moduleName != _packageName && !moduleName.StartsWith($"{_packageName}.")
            && moduleName != "Main" && moduleName != string.Empty && moduleName != "Meta")
        {
            _lexer.GetBuildState().Add(LogRepo.InvalidModuleName, $"Module name '{moduleName}' must start with the package name '{_packageName}.' or be 'Main'.");
        }

        ValidateToken(_lexer.Current(), ';');

        return moduleName;
    }

    private void ParseUsings(ModuleContext moduleContext)
    {
        while (_lexer.HasNext())
        {
            LexerState peeked = _lexer.Peek();
            if (peeked.Token != Tokens.Using)
            {
                break;
            }

            _lexer.Next();

            LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier);
            string usingName = ParseModuleName();

            BuildState buildState = _lexer.GetBuildState();

            ValidateToken(_lexer.Current(), ';');

            if (usingName != moduleContext.ModuleName().Name)
            {
                Module mod = moduleContext.ModuleRegistry.Get(usingName, false);
                moduleContext.AddUsing(mod, buildState);
            }
            else
            {
                buildState.Add(LogRepo.UsingCurrentModule, "Can not use the current module.");
            }
        }
    }

    private string ParseModuleName()
    {
        var sb = new StringBuilder();

        LexerState state = ValidateToken(_lexer.Current(), Tokens.Identifier);
        string identfier = state.IdentifierStr();

        if (identfier == "__internal_base_module")
        {
            _lexer.Next();
            return string.Empty;
        }

        sb.Append(state.IdentifierStr());

        while ((_lexer.Next()).Token == '.')
        {
            sb.Append(".");

            state = _lexer.Next();
            if (state.Token != Tokens.Identifier)
            {
                _lexer.GetBuildState().Add(
                    LogRepo.UnexpectedToken,
                    "Expected continuation of module name after '.'");
                _lexer.Next();
                break;
            }

            sb.Append(state.IdentifierStr());
        }

        return sb.ToString();
    }

    private IExpr Parse(out bool isBlock)
    {
        IExpr expr = ParsePrimary(out isBlock);

        if(isBlock)
        {
            return expr;
        }

        expr = ParseUnary(expr);

        return ParseBinOpRhs(0, expr);
    }

    public ITopLevelExpr? ParseTopLevel()
    {
        do
        {
            LexerState state = _lexer.Current();
            switch (state.Token)
            {
                case Tokens.Extern:
                    return ParseExtern();
                case Tokens.Struct:
                    return ParseStruct(AccessModifier.Private);
                case Tokens.Pub:
                    return ParsePubOrExport(false);
                case Tokens.Export:
                    return ParsePubOrExport(true);
                case Tokens.Enum:
                    return ParseEnum(AccessModifier.Private);
                case Tokens.Constraint:
                    return ParseConstraint(AccessModifier.Private);
                case Tokens.Fn:
                    return ParseFunctionDefinitionFull(AccessModifier.Private, null);
                case Tokens.Identifier:
                    return ParseGlobalVariable(AccessModifier.Private);
                default:
                    _lexer.GetBuildState().Add(
                        LogRepo.ExprAtWrongLevel,
                        $"Found unexpected token: '{Tokens.ToString(state.Token)}'.");

                    if (_lexer.HasNext())
                    {
                        state = _lexer.Next();
                    }

                    break;
            }
        } while (_lexer.HasNext());

        return null;
    }

    public IExpr ParsePrimary(out bool isBlock)
    {
        do
        {
            LexerState state = _lexer.Current();
            switch (state.Token)
            {
                case Tokens.Extern:
                case Tokens.Struct:
                case Tokens.Pub:
                case Tokens.Export:
                case Tokens.Enum:
                case Tokens.Constraint:
                case Tokens.Fn:
                    string str = Tokens.ToString(state.Token);

                    _lexer.GetBuildState().Add(
                        LogRepo.ExprAtWrongLevel,
                        $"Unexpected '{str}' keyword. '{str}' can only be used at the top level.");

                    _lexer.SkipToAfterCharPair('{', '}', 0);
                    _lexer.Back();

                    isBlock = true;
                    return new VoidExpr();
                case Tokens.Identifier:
                    return ParseIdentifier(out isBlock);
                case Tokens.Number:
                    isBlock = false;
                    return ParseNumber();
                case Tokens.String:
                    isBlock = false;
                    return ParseString();
                case Tokens.Return:
                    isBlock = false;
                    return ParseReturn();
                case '{':
                    isBlock = true;
                    return ParseBlock();
                case '(':
                    isBlock = false;
                    return ParseBrackets();
                case '&':
                    isBlock = false;
                    return ParseGetPtr();
                case '*':
                    isBlock = false;
                    return ParseDereference();
                case Tokens.True:
                case Tokens.False:
                    BuildState buildState = _lexer.GetBuildState();
                    _lexer.Next();
                    isBlock = false;
                    return new BoolExpr(state.Token == Tokens.True, buildState);
                case Tokens.If:
                    isBlock = true;
                    return ParseIf(false);
                case Tokens.MetaIf:
                    isBlock = true;
                    return ParseIf(true);
                case '-':
                    isBlock = false;
                    return ParseNegate();
                case '!':
                    isBlock = false;
                    return ParseInvert();
                case Tokens.While:
                    isBlock = true;
                    return ParseWhile();
                case Tokens.Break:
                    isBlock = false;
                    return ParseBreak();
                case Tokens.Continue:
                    isBlock = false;
                    return ParseContinue();
                case Tokens.Panic:
                    isBlock = false;
                    return ParsePanic();
                case Tokens.For:
                    isBlock = true;
                    return ParseFor();
                case Tokens.Switch:
                    isBlock = true;
                    return ParseSwitch();
                case Tokens.Using:
                    isBlock = true;
                    return ParseUsing();
                case Tokens.Unsafe:
                    isBlock = true;
                    return ParseUnsafe();
                case '[':
                    isBlock = false;
                    return ParseArrayInit();
                case Tokens.EmptyIndex:
                    isBlock = false;
                    return ParseEmptyArrayInit();
                case Tokens.Typeof:
                    isBlock = false;
                    return ParseTypeof();
                case Tokens.Sizeof:
                    isBlock = false;
                    return ParseSizeof();
                case Tokens.BitAnd:
                case Tokens.BitOr:
                case Tokens.BitXor:
                case Tokens.BitShiftLeft:
                case Tokens.BitShiftRight:
                    isBlock = false;
                    return ParseBinaryBitwise(state.Token);
                case Tokens.BitNot:
                    isBlock = false;
                    return ParseBitwiseNot();
                case Tokens.MetaInfo:
                case Tokens.MetaWarn:
                case Tokens.MetaError:
                case Tokens.MetaLog:
                    isBlock = false;
                    return ParseMetaLog(state.Token);
                case Tokens.MetaFunctionName:
                    isBlock = false;
                    return ParseMetaFunctionName();
                case Tokens.MetaOs:
                    isBlock = false;
                    return ParseMetaOs();
                case Tokens.Default:
                    isBlock = false;
                    return ParseDefault();
                case Tokens.Defer:
                    return ParseDefer(out isBlock);
                case Tokens.MetaCompileFlag:
                    isBlock = false;
                    return ParseMetaCompileFlag();
                default:
                    _lexer.GetBuildState().Add(
                        LogRepo.UnexpectedToken,
                        $"Found unexpected token: '{Tokens.ToString(state.Token)}'.");

                    if (_lexer.HasNext())
                    {
                        state = _lexer.Next();
                    }
                    break;
            }
        } while (_lexer.HasNext());

        isBlock = false;
        return new VoidExpr();
    }

    private IExpr ParseIdentifier(out bool isBlock)
    {
        string identifierStr = _lexer.Current().IdentifierStr();
        BuildState initialBuildState = _lexer.GetBuildState();

        LexerState peeked = _lexer.Peek();
        if (peeked.Token == '(' || peeked.Token == '!' || peeked.Token == Tokens.DoubleColon)
        {
            if (peeked.Token == '!')
            {
                int saved = _lexer.Progress;
                _lexer.Next();
                peeked = _lexer.Peek();

                GenericArgumentDescription[]? genericArgs = GenericParser.ParseGenericArgumentDescriptions(_lexer, _primitives);
                if(genericArgs == null || (_lexer.Peek().Token != '(' && _lexer.Peek().Token != Tokens.DoubleColon))
                {
                    _lexer.SetProgress(saved);
                }
                else if(_lexer.Peek().Token == '(')
                {
                    isBlock = false;
                    return ParseCall(identifierStr, genericArgs);
                }
                else
                {
                    isBlock = false;
                    _lexer.Next();
                    return ParseEnumInit(
                        new TypeDescription(
                            [LexerState.Identifier(identifierStr, initialBuildState.Location)],
                            genericArgs,
                            initialBuildState));
                }
            }
            else if(peeked.Token == '(')
            {
                isBlock = false;
                return ParseCall(identifierStr, null);
            }
            else
            {
                isBlock = false;
                _lexer.Next();
                return ParseEnumInit(
                        new TypeDescription(
                            [LexerState.Identifier(identifierStr, initialBuildState.Location)],
                            null,
                            initialBuildState));
            }
        }

        if (peeked.Token == Tokens.Identifier || peeked.Token == Tokens.Fn)
        {
            isBlock = false;
            _lexer.Next();
            BuildState newVariableBuildStae = _lexer.GetBuildState();
            TypeDescription newVariableType = TypeParser.ReadType(_lexer, _primitives);
            return ParseNewVariable(newVariableType, identifierStr, newVariableBuildStae);
        }

        // For array access and multiplication
        if(peeked.Token == '[' || peeked.Token == '*')
        {
            isBlock = false;
            _lexer.Next();
            return new IdentifierLookupExpr(identifierStr, _lexer.GetBuildState());
        }

        if(peeked.Token == Tokens.Var)
        {
            isBlock = false;
            _lexer.Next();
            _lexer.Next();

            bool mut = false;
            if(_lexer.Current().Token == Tokens.Mut)
            {
                mut = true;
                _lexer.Next();
            }

            ValidateToken(_lexer.Current(), '=');
            _lexer.Next();

            IExpr rhs = Parse(out bool _);

            return new VarExpr(identifierStr, mut, rhs, initialBuildState);
        }

        int saveState = _lexer.Progress;
        TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

        LexerState state = _lexer.Next();

        if(state.Token == Tokens.DoubleColon)
        {
            isBlock = false;
            return ParseEnumInit(type);
        }

        if(state.Token == '{')
        {
            isBlock = false;
            return ParseStructInit(type);
        }

        if (state.Token != Tokens.Identifier && state.Token != Tokens.Operator)
        {
            _lexer.SetProgress(saveState);
            _lexer.Next();
            isBlock = false;
            return new IdentifierLookupExpr(identifierStr, _lexer.GetBuildState());
        }

        _lexer.GetBuildState().Add(LogRepo.UnexpectedExpression, "Could not determine the meaning of the expression.");
        isBlock = false;
        return new VoidExpr();
    }

    private VariableDeclarationExpr ParseNewVariable(
        TypeDescription type,
        string name,
        BuildState buildState)
    {
        _lexer.Next();

        return new VariableDeclarationExpr(name, type, buildState);
    }

    private CallExpr ParseCall(string name, GenericArgumentDescription[]? genericArgs)
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');

        LexerState state = _lexer.Next();
        (IExpr[] args, NamedFunctionArgumentDescription[] namedArgs) = ParseArguments(')', true);

        state = _lexer.Next();

        return new CallExpr(name, args, namedArgs, buildState, genericArgs);
    }

    private (IExpr[], NamedFunctionArgumentDescription[]) ParseArguments(int endToken, bool allowOptionalParams)
    {
        LexerState state = _lexer.Current();
        var args = new List<IExpr>();
        var namedArgs = new List<NamedFunctionArgumentDescription>();
        while (state.Token != Tokens.Eof && state.Token != endToken)
        {
            string? name = null;
            if(allowOptionalParams && _lexer.Peek().Token == ':')
            {
                state = ValidateToken(state, Tokens.Identifier);
                
                name = state.IdentifierStr();
                
                _lexer.Next();
                _lexer.Next();
            }

            IExpr expr = Parse(out bool _);

            if (name == null)
            {
                args.Add(expr);
            }
            else
            {
                namedArgs.Add(new NamedFunctionArgumentDescription(name, expr));
            }

            state = _lexer.Current();

            if (state.Token == ',')
            {
                state = _lexer.Next();
                continue;
            }

            state = ValidateToken(state, endToken);
        }

        return (args.ToArray(), namedArgs.ToArray());
    }

    private EnumInitExpr ParseEnumInit(TypeDescription type)
    {
        LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier);
        string variantName = state.IdentifierStr();

        BuildState buildState = _lexer.GetBuildState();
        
        state = _lexer.Next();

        var fieldInits = new FieldInitDescription[0];
        if(state.Token == '{')
        {
            fieldInits = ParseFieldInits(out IExpr? spread);

            if(spread != null)
            {
                buildState.Add(LogRepo.InvalidEnumInit, "Spread is not allowed in enum initialisers.");
            }
        }

        return new EnumInitExpr(type, variantName, fieldInits, buildState);
    }

    private StructInitExpr ParseStructInit(TypeDescription type)
    {
        BuildState buildState = _lexer.GetBuildState();

        var fieldInits = ParseFieldInits(out IExpr? spread);

        return new StructInitExpr(type, fieldInits.ToArray(), spread, buildState);
    }

    private FieldInitDescription[] ParseFieldInits(out IExpr? spread)
    {
        LexerState state = _lexer.Next();

        var fields = new List<FieldInitDescription>();
        spread = null;
        while (state.Token != Tokens.Eof && state.Token != '}')
        {
            if (state.Token == '.')
            {
                state = ValidateToken(_lexer.Next(), '.');
                _lexer.Next();

                if(spread != null)
                {
                    _lexer.GetBuildState().Add(LogRepo.InvalidStructInit, "Only one spread is allowed per initialiser.");
                }

                spread = Parse(out bool _);
                state = _lexer.Current();
            }
            else
            {
                state = ValidateToken(state, Tokens.Identifier);
                string fieldName = state.IdentifierStr();

                state = ValidateToken(_lexer.Next(), ':');
                state = _lexer.Next();

                IExpr expr = Parse(out bool _);
                state = _lexer.Current();

                fields.Add(new FieldInitDescription(fieldName, expr));
            }

            if (state.Token == ',')
            {
                state = _lexer.Next();
            }
            else if (state.Token == '}')
            {
                break;
            }
        }

        state = _lexer.Next();
        return fields.ToArray();
    }

    private ITopLevelExpr ParseFunctionDefinitionFull(AccessModifier access, string? containingStruct)
    {
        int startProgress = _lexer.Progress - 1;

        LexerState state = _lexer.Next();
        bool @unsafe = false;
        if(state.Token == Tokens.Unsafe)
        {
            @unsafe = true;
            state = _lexer.Next();
        }

        string funcName;
        if (state.Token == Tokens.Operator)
        {
            _lexer.GetBuildState().Add(LogRepo.InvalidOperatorOverload, "Operator overloads can only be declared inside structs.");
            state = _lexer.Next();
            funcName = $"operator{(char)state.Token}";
        }
        else
        {
            state = ValidateToken(state, Tokens.Identifier);
            funcName = state.IdentifierStr();
        }

        return ParseFunctionDefinitionWithName(
            funcName,
            access,
            @unsafe,
            startProgress,
            containingStruct);
    }

    private ITopLevelExpr ParseFunctionDefinitionWithName(
        string funcName,
        AccessModifier access,
        bool @unsafe,
        int startProgress,
        string? containingStruct)
    {
        BuildState buildState = _lexer.GetBuildState();

        string[]? genericArgs = GenericParser.ParseGenericArgumentDefinitions(_lexer);

        (FunctionArgumentDescription[] args, OptionalFunctionArgumentDescription[] optionalArgs) = ParseFunctionArguments();
        args = [Internals.ContextFunctionArgumentDescription(buildState), .. args];

        TypeDescription returnType;
        if (_lexer.Current().Token != '{' && _lexer.Current().Token != Tokens.Where)
        {
            returnType = TypeParser.ReadType(_lexer, _primitives);
            _lexer.Next();
        }
        else
        {
            returnType = new TypeDescription(_primitives.Void, _lexer.GetBuildState());
        }

        var genericConstraints = new GenericConstraint[0];
        if (_lexer.Current().Token == Tokens.Where)
        {
            genericConstraints = GenericParser.ParseGenericArgumentDefinitionConstraints(_lexer, genericArgs, _primitives);
        }

        LexerState state = ValidateToken(_lexer.Current(), '{');
        _lexer.Next();

        IExpr[] body = ParseBlockExpressions();

        if (genericArgs != null)
        {
            LexerState[] lexerStates = _lexer.ReadStateBetweenPositions(startProgress, _lexer.Progress);
            return new GenericFunctionExpr(
                funcName,
                returnType,
                args,
                optionalArgs,
                access,
                @unsafe,
                genericArgs,
                genericConstraints,
                body,
                buildState,
                lexerStates,
                _fromLibrary ? ExternSource.Raptor : ExternSource.None,
                _packageName);
        }

        return new FunctionExpr(
            funcName,
            returnType,
            args,
            optionalArgs,
            access,
            @unsafe,
            containingStruct,
            body,
            buildState,
            false,
            _packageName);
    }

    private BlockExpr ParseBlock(bool newScope = true)
    {
        BuildState buildState = _lexer.GetBuildState();
        LexerState state = _lexer.Next();

        IExpr[] body = ParseBlockExpressions();

        return new BlockExpr(body, newScope, buildState);
    }

    private IExpr[] ParseBlockExpressions()
    {
        LexerState state = _lexer.Current();

        var body = new List<IExpr>();
        while (state.Token != Tokens.Eof && state.Token != '}')
        {
            body.Add(Parse(out bool isBodyElementBlock));
            state = _lexer.Current();

            if (!isBodyElementBlock)
            {
                state = ValidateToken(state, ';');
            }

            state = _lexer.Next();
        }

        ValidateToken(state, '}');

        return body.ToArray();
    }

    private IExpr ParseNumber()
    {
        BuildState buildState = _lexer.GetBuildState();
        string numStr = _lexer.Current().NumStr();

        if(!numStr.Contains('.'))
        {
            if (!int.TryParse(numStr, out int intVal))
            {
                buildState.Add(
                    LogRepo.InvalidNumericValue,
                    $"Invalid integer value: {numStr}");

                intVal = 0;
            }

            _lexer.Next();

            return new IntegerConstantExpr(intVal, buildState);
        }

        if (!float.TryParse(numStr, out float floatVal))
        {
            buildState.Add(
                LogRepo.InvalidNumericValue,
                $"Invalid floating point value: {numStr}");

            floatVal = 0;
        }

        _lexer.Next();

        return new FloatConstantExpr(floatVal, buildState);
    }

    private StringExpr ParseString()
    {
        BuildState buildState = _lexer.GetBuildState();
        LexerState state = _lexer.Current();
        string str = state.String();

        _lexer.Next();

        return new StringExpr(str, buildState);
    }

    private FunctionExpr ParseExtern()
    {
        string functionName = ValidateToken(_lexer.Next(), Tokens.Identifier).IdentifierStr();

        BuildState buildState = _lexer.GetBuildState();

        (FunctionArgumentDescription[] args, OptionalFunctionArgumentDescription[] optionalArgs) = ParseFunctionArguments();
        if(optionalArgs.Length > 0)
        {
            buildState.Add(LogRepo.InvalidFunctionParameter, "extern functions cannot have optional parameters.");
        }

        TypeDescription returnType;
        if (_lexer.Current().Token != ';')
        {
            returnType = TypeParser.ReadType(_lexer, _primitives);
            _lexer.Next();
        }
        else
        {
            returnType = new TypeDescription(_primitives.Void, _lexer.GetBuildState());
        }

        ValidateToken(_lexer.Current(), ';');

        return new FunctionExpr(
            functionName,
            returnType,
            args,
            optionalArgs,
            AccessModifier.Public,
            false,
            null,
            null,
            buildState,
            false,
            _packageName);
    }

    private IExpr ParseReturn()
    {
        BuildState buildState = _lexer.GetBuildState();
        LexerState state = _lexer.Next();

        if(state.Token == ';')
        {
            return new ReturnExpr(null, buildState); 
        }

        IExpr toReturn = Parse(out bool _);
        return new ReturnExpr(toReturn, buildState);
    }

    private IExpr ParseBrackets()
    {
        _lexer.Next();
        IExpr expr = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');
        _lexer.Next();

        return expr;
    }

    private GetPtrExpr ParseGetPtr()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        IExpr expr = ParsePrimary(out bool _);

        // Dereference the result of struct access, index, or function pointer call instead of just the first part
        int currentToken = _lexer.Current().Token;
        if (currentToken == '.' || currentToken == '[' || currentToken == '(')
        {
            expr = ParseBinOpRhs(0, expr);
        }

        return new GetPtrExpr(expr, buildState);
    }

    private DereferenceExpr ParseDereference()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        IExpr expr = ParsePrimary(out bool _);

        // Dereference the result of struct access, index, or function pointer call instead of just the first part
        int currentToken = _lexer.Current().Token;
        if(currentToken == '.' || currentToken == '[' || currentToken == '(')
        {
            expr = ParseBinOpRhs(0, expr);
        }

        return new DereferenceExpr(expr, buildState);
    }

    private ITopLevelExpr ParseStruct(AccessModifier access)
    {
        int startProgress = _lexer.Progress;
        LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier);
        BuildState buildState = _lexer.GetBuildState();

        if(access == AccessModifier.Get)
        {
            buildState.Add(LogRepo.InvalidGet, "Structs cannot have the access modifier 'get'.");
        }

        string structName = state.IdentifierStr();

        // The ! is optional in type definitions, but if it's present it must have generic args
        if(_lexer.Peek().Token == '!')
        {
            _lexer.Next();
            if(_lexer.Peek().Token != '<')
            {
                buildState.Add(LogRepo.UnexpectedToken, $"Unexpected token: {Tokens.ToString(_lexer.Peek().Token)}");
            }
        }

        string[]? genericArgDefinitions = GenericParser.ParseGenericArgumentDefinitions(_lexer);

        state = _lexer.Next();

        var fields = new List<StructFieldDescription>();
        var operatorOverloads = new List<FunctionExpr>();

        AccessModifier shorthandFieldAccess = access == AccessModifier.Private ? AccessModifier.Private : AccessModifier.Public;
        bool isShorthand = state.Token == '(';
        if (isShorthand)
        {
            state = _lexer.Next();
            while (state.Token != Tokens.Eof && state.Token != ')')
            {
                state = ValidateToken(state, Tokens.Identifier);
                string fieldName = state.IdentifierStr();

                state = _lexer.Next();
                TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

                state = _lexer.Next();

                IExpr? defaultValue = null;
                if(state.Token == '=')
                {
                    state = _lexer.Next();
                    defaultValue = Parse(out bool _);
                    state = _lexer.Current();
                }

                fields.Add(new StructFieldDescription(fieldName, type, shorthandFieldAccess, defaultValue));

                if (state.Token == ')')
                {
                    break;
                }

                state = ValidateToken(state, ',');
                state = _lexer.Next();
            }

            ValidateToken(state, ')');
            _lexer.Next();
        }

        var genericConstraints = new GenericConstraint[0];
        if(_lexer.Current().Token == Tokens.Where)
        {
            genericConstraints = GenericParser.ParseGenericArgumentDefinitionConstraints(_lexer, genericArgDefinitions, _primitives);
        }

        bool hasBody = true;
        if (isShorthand && _lexer.Current().Token == ';')
        {
            hasBody = false;
        }
        else
        {
            state = ValidateToken(_lexer.Current(), '{');
            state = _lexer.Next();
        }

        while (hasBody && state.Token != Tokens.Eof && state.Token != '}')
        {
            if(state.Token != Tokens.Fn)
            {
                AccessModifier fieldAccess = AccessModifier.Private;
                if (state.Token == Tokens.Pub)
                {
                    fieldAccess = AccessModifier.Public;
                    state = _lexer.Next();
                }
                else if (state.Token == Tokens.Get)
                {
                    fieldAccess = AccessModifier.Get;
                    state = _lexer.Next();
                }

                state = ValidateToken(_lexer.Current(), Tokens.Identifier);
                string fieldName = state.IdentifierStr();

                state = _lexer.Next();
                TypeDescription type = TypeParser.ReadType(_lexer, _primitives);
                state = _lexer.Next();

                IExpr? defaultValue = null;
                if (state.Token == '=')
                {
                    state = _lexer.Next();
                    defaultValue = Parse(out bool _);
                    state = _lexer.Current();
                }

                if (isShorthand)
                {
                    buildState.Add(
                        LogRepo.InvalidStructMember,
                        $"Struct '{structName}' defines its fields in its parameter list, so field '{fieldName}' can not be defined in the body.");
                }

                fields.Add(new StructFieldDescription(fieldName, type, fieldAccess, defaultValue));

                ValidateToken(state, ';');
                state = _lexer.Next();
                continue;
            }

            state = _lexer.Next();

            int startProgressElement = _lexer.Progress;

            state = ValidateToken(state, Tokens.Operator);
            state = _lexer.Next();
            if (!Tokens.IsValidTokenToOperatorOverload(state.Token))
            {
                _lexer.GetBuildState().Add(
                    LogRepo.InvalidOperatorOverload,
                    $"Can not operator overload '{Tokens.ToString(state.Token)}'.");
            }

            string operatorOverloadName = $"operator{state.Token}";

            ITopLevelExpr operatorOverload = ParseFunctionDefinitionWithName(
                operatorOverloadName,
                access,
                false,
                startProgressElement,
                structName);

            if (operatorOverload is not FunctionExpr operatorOverloadExpr)
            {
                _lexer.GetBuildState().Add(LogRepo.InvalidOperatorOverload, "Operator overloads must be non-generic functions.");
                continue;
            }

            operatorOverloads.Add(operatorOverloadExpr);

            state = _lexer.Next();
        }

        if (hasBody)
        {
            ValidateToken(state, '}');
        }

        if(genericArgDefinitions != null)
        {
            LexerState[] lexerStates =
            [
                LexerState.SimpleToken(Tokens.Struct, CodeLocation.None),
                .._lexer.ReadStateBetweenPositions(startProgress, _lexer.Progress)
            ];

            return new GenericStructExpr(
                structName,
                fields.ToArray(),
                access,
                genericArgDefinitions,
                genericConstraints,
                operatorOverloads.ToArray(),
                buildState,
                lexerStates,
                _outputType,
                _fromLibrary,
                _packageName);
        }

        return new StructExpr(
            structName,
            fields.ToArray(),
            access,
            buildState,
            operatorOverloads.ToArray(),
            _fromLibrary,
            _packageName,
            false);
    }

    private ITopLevelExpr ParsePubOrExport(bool export)
    {
        AccessModifier modifier = export ? AccessModifier.Export : AccessModifier.Public;

        LexerState state = _lexer.Next();

        if (state.Token == Tokens.Struct)
        {
            return ParseStruct(modifier);
        }
        
        if (state.Token == Tokens.Enum)
        {
            return ParseEnum(modifier);
        }

        if(state.Token == Tokens.Constraint)
        {
            return ParseConstraint(modifier);
        }

        if(state.Token == Tokens.Fn)
        {
            return ParseFunctionDefinitionFull(modifier, null);
        }

        ValidateToken(state, Tokens.Identifier);
        return ParseGlobalVariable(modifier);
    }

    private IExpr ParseIf(bool meta)
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();

        IExpr cond = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');

        ValidateToken(_lexer.Next(), '{');
        BlockExpr ifBody = ParseBlock(!meta);

        IExpr? elseBody = null;
        if ((!meta && _lexer.Peek().Token == Tokens.Else) || (meta && _lexer.Peek().Token == Tokens.MetaElse))
        {
            _lexer.Next();
            _lexer.Next();
            if (_lexer.Current().Token == Tokens.If)
            {
                elseBody = ParseIf(meta);
            }
            else
            {
                ValidateToken(_lexer.Current(), '{');
                elseBody = ParseBlock(!meta);
            }
        }

        BuildState endBuildState = _lexer.GetBuildState();

        return meta
            ? new MetaIfExpr(cond, ifBody, elseBody, buildState)
            : new IfExpr(cond, ifBody, elseBody, buildState, endBuildState);
    }

    private IExpr ParseInvert()
    {
        BuildState buildState = _lexer.GetBuildState();
        _lexer.Next();

        IExpr expr = ParsePrimary(out _);
        return new InvertExpr(expr, buildState);
    }

    private IExpr ParseNegate()
    {
        BuildState buildState = _lexer.GetBuildState();
        _lexer.Next();

        IExpr expr = ParsePrimary(out _);
        return new NegationExpr(expr, buildState);
    }

    private IExpr ParseWhile()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();

        IExpr cond = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');

        ValidateToken(_lexer.Next(), '{');
        _lexer.Next();

        IExpr[] body = ParseBlockExpressions();

        return new WhileExpr(cond, body, buildState);
    }

    private IExpr ParseContinue()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        return new ContinueExpr(buildState);
    }

    private IExpr ParsePanic()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        IExpr message = Parse(out bool _);

        return new PanicExpr(message, buildState);
    }

    private IExpr ParseBreak()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        return new BreakExpr(buildState);
    }

    private IExpr ParseFor()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        LexerState state = _lexer.Next();

        state = ValidateToken(state, Tokens.Identifier);

        string varName = state.IdentifierStr();
        var type = new TypeDescription(_primitives.I32, buildState);

        var variableExpr = new VariableDeclarationExpr(varName, type, buildState);

        state = _lexer.Next();
        ValidateToken(state, Tokens.In);
        _lexer.Next();

        IExpr start = Parse(out bool _);

        ValidateToken(_lexer.Current(), '.');
        ValidateToken(_lexer.Next(), '.');
        _lexer.Next();

        IExpr end = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');

        ValidateToken(_lexer.Next(), '{');

        _lexer.Next();
        IExpr[] body = ParseBlockExpressions();

        return new ForExpr(variableExpr, start, end, body, buildState);
    }

    private ITopLevelExpr ParseEnum(AccessModifier accessModifier)
    {
        BuildState initBuildState = _lexer.GetBuildState();

        int startProgress = _lexer.Progress;
        LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier);
        string enumName = state.IdentifierStr();

        // The ! is optional in type definitions, but if it's present it must have generic args
        if (_lexer.Peek().Token == '!')
        {
            _lexer.Next();
            if (_lexer.Peek().Token != '<')
            {
                initBuildState.Add(LogRepo.UnexpectedToken, $"Unexpected token: {Tokens.ToString(_lexer.Peek().Token)}");
            }
        }

        string[]? genericArgDefinitions = GenericParser.ParseGenericArgumentDefinitions(_lexer);

        state = _lexer.Next();

        var genericConstraints = new GenericConstraint[0];
        if (_lexer.Current().Token == Tokens.Where)
        {
            genericConstraints = GenericParser.ParseGenericArgumentDefinitionConstraints(_lexer, genericArgDefinitions, _primitives);
        }

        state = ValidateToken(_lexer.Current(), '{');
        state = _lexer.Next();

        var items = new Dictionary<string, EnumVariantDescription>();

        int maxValue = int.MinValue;
        int counter = 0;
        var methods = new List<IExpr>();
        while (_lexer.Current().Token != '}' && _lexer.Current().Token != Tokens.Eof)
        {
            state = ValidateToken(state, Tokens.Identifier);
            string itemName = state.IdentifierStr();
            if (items.ContainsKey(itemName))
            {
                items.Remove(itemName);
                _lexer.GetBuildState().Add(LogRepo.DuplicateEnumItem, $"Duplicate enum item found: '{itemName}'.");
            }

            state = _lexer.Next();
            StructFieldDescription[] fields = ParseEnumVariantFields(ref state);

            int itemValue = counter;
            if (state.Token == '=')
            {
                state = ValidateToken(_lexer.Next(), Tokens.Number);
                itemValue = int.Parse(state.NumStr());
                state = _lexer.Next();

                if (itemValue >= maxValue)
                {
                    maxValue = itemValue + 1;
                    counter = itemValue + 1;
                }
            }
            else
            {
                counter++;
                maxValue = counter;
            }

            items.Add(itemName, new EnumVariantDescription(itemValue, fields));

            if (state.Token != ',' && state.Token != '}')
            {
                _lexer.GetBuildState().Add(LogRepo.UnexpectedToken, "Expected either ',' or '}' after enum item.");
            }

            if(state.Token == '}')
            {
                break;
            }

            state = _lexer.Next();
            if(state.Token == '}')
            {
                break;
            }
        }

        if(items.Count == 0)
        {
            _lexer.GetBuildState().Add(LogRepo.InvalidEnumStructure, "Enums must have at least one item.");
        }

        if(genericArgDefinitions != null)
        {
            LexerState[] lexerStates = 
            [
                LexerState.SimpleToken(Tokens.Enum, CodeLocation.None),
                .._lexer.ReadStateBetweenPositions(startProgress, _lexer.Progress)
            ];

            return new GenericEnumExpr(
                enumName,
                items,
                accessModifier,
                genericArgDefinitions,
                genericConstraints,
                initBuildState,
                lexerStates,
                _outputType,
                _fromLibrary,
                _packageName);
        }

        return new EnumExpr(
            enumName,
            items,
            accessModifier,
            initBuildState,
            _fromLibrary,
            _packageName,
            false);
    }

    private StructFieldDescription[] ParseEnumVariantFields(ref LexerState state)
    {
        var fields = new List<StructFieldDescription>();
        if (state.Token == '{')
        {
            state = _lexer.Next();
            while (_lexer.HasNext() && state.Token != '}')
            {
                state = ValidateToken(state, Tokens.Identifier);
                string name = state.IdentifierStr();

                state = _lexer.Next();
                TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

                fields.Add(new StructFieldDescription(name, type, AccessModifier.Public, null));

                state = _lexer.Next();
                if (state.Token == '}')
                {
                    break;
                }

                state = ValidateToken(state, ',');
                state = _lexer.Next();
            }

            state = _lexer.Next();
        }

        return fields.ToArray();
    }

    private IExpr ParseSwitch()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();
        IExpr switchOn = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');

        LexerState state = ValidateToken(_lexer.Next(), '{');
        state = _lexer.Next();

        SwitchBlock? defaultBody = null;

        var sections = new Dictionary<SwitchCase, SwitchBlock>();
        var fallThroughs = new Dictionary<SwitchCase, SwitchCase>();
        var currentFallThroughs = new List<SwitchCase>();

        while (_lexer.HasNext() && (state.Token == Tokens.Case || state.Token == Tokens.Default))
        {
            if (state.Token == Tokens.Case)
            {
                BuildState initBuildState = _lexer.GetBuildState();

                if (defaultBody != null)
                {
                    initBuildState.Add(LogRepo.DefaultNotLast, "Default blocks must come last.");
                }

                state = _lexer.Next();
                SwitchCase switchCase = ParseSwitchCase(ref state, initBuildState);

                state = ValidateToken(_lexer.Next(), ':');
                if (_lexer.Peek().Token == Tokens.Case || _lexer.Peek().Token == Tokens.Default)
                {
                    state = _lexer.Next();
                    currentFallThroughs.Add(switchCase);
                    continue;
                }

                var expressions = new List<IExpr>();
                while (true)
                {
                    state = _lexer.Next();
                    IExpr expr = Parse(out bool _);
                    expressions.Add(expr);

                    if (!_lexer.HasNext())
                    {
                        break;
                    }

                    LexerState peeked = _lexer.Peek();
                    if (peeked.Token == Tokens.Case || peeked.Token == Tokens.Default || peeked.Token == '}')
                    {
                        break;
                    }
                }

                state = _lexer.Next();

                if (!sections.ContainsKey(switchCase) && !fallThroughs.ContainsKey(switchCase))
                {
                    sections.Add(
                        switchCase,
                        new SwitchBlock(expressions.ToArray(), initBuildState));
                }
                else
                {
                    initBuildState.Add(LogRepo.DuplicateSwitchCases, "Multiple cases found for the same label.");
                }

                if (switchCase is EnumCase enumCase && enumCase.Extracts.Length > 0 && currentFallThroughs.Count > 0)
                {
                    initBuildState.Add(LogRepo.InvalidFallThrough, "Can not extract fields and fall through.");
                }

                foreach (SwitchCase fallThrough in currentFallThroughs)
                {
                    if (fallThrough is EnumCase fallThroughEnumCase && fallThroughEnumCase.Extracts.Length > 0)
                    {
                        initBuildState.Add(LogRepo.InvalidFallThrough, "Can not extract fields and fall through.");
                    }

                    if (!sections.ContainsKey(fallThrough) && !fallThroughs.ContainsKey(fallThrough))
                    {
                        fallThroughs.Add(fallThrough, switchCase);
                    }
                    else
                    {
                        initBuildState.Add(LogRepo.DuplicateSwitchCases, "Multiple cases found for the same label.");
                    }
                }

                currentFallThroughs.Clear();
            }
            else if (state.Token == Tokens.Default)
            {
                if (currentFallThroughs.Count > 0)
                {
                    _lexer.GetBuildState().Add(LogRepo.InvalidFallThrough, "Can not fall through to default.");
                    currentFallThroughs.Clear();
                }

                if (defaultBody != null)
                {
                    _lexer.GetBuildState().Add(LogRepo.MultipleDefaultsInSwitch, "Can not have multiple default blocks in a switch.");
                }

                state = ValidateToken(_lexer.Next(), ':');

                var expressions = new List<IExpr>();
                while (true)
                {
                    state = _lexer.Next();
                    IExpr expr = Parse(out bool _);
                    expressions.Add(expr);

                    if (!_lexer.HasNext())
                    {
                        break;
                    }

                    LexerState peeked = _lexer.Peek();
                    if (peeked.Token == Tokens.Case || peeked.Token == Tokens.Default || peeked.Token == '}')
                    {
                        break;
                    }
                }

                state = _lexer.Next();

                defaultBody = new SwitchBlock(expressions.ToArray(), _lexer.GetBuildState());
            }
            else
            {
                throw new CompilerException("Expected either 'case' or 'default'.");
            }
        }

        if (currentFallThroughs.Count > 0)
        {
            _lexer.GetBuildState().Add(LogRepo.InvalidFallThrough, "Can not fall through out of a switch.");
        }

        return new SwitchExpr(
            switchOn,
            sections,
            fallThroughs,
            defaultBody,
            buildState);
    }

    private SwitchCase ParseSwitchCase(ref LexerState state, BuildState initBuildState)
    {
        SwitchCase switchCase;
        if (state.Token == Tokens.Number)
        {
            string value = state.NumStr();
            if (!int.TryParse(value, out int parsedValue))
            {
                initBuildState.Add(LogRepo.InvalidCaseLabel, "Case label must be an integer or enum value.");
            }
            switchCase = new IntCase(parsedValue);
        }
        else if (state.Token == '.')
        {
            state = _lexer.Next();
            string enumLabel = state.IdentifierStr();

            string[] extracts = ParseEnumSwitchExtracts(ref state);

            switchCase = new EnumCase(enumLabel, extracts);
        }
        else
        {
            _lexer.GetBuildState().Add(LogRepo.InvalidCaseLabel, "Expected case label to either be an integer or enum value beginning with '.'");
            switchCase = new IntCase(0);
        }

        return switchCase;
    }

    private string[] ParseEnumSwitchExtracts(ref LexerState state)
    {
        var extracts = new List<string>();
        if (_lexer.Peek().Token == '(')
        {
            state = _lexer.Next();

            while (_lexer.HasNext())
            {
                state = ValidateToken(_lexer.Next(), Tokens.Identifier);
                string extractName = state.IdentifierStr();
                if (!extracts.Contains(extractName))
                {
                    extracts.Add(extractName);
                }
                else
                {
                    _lexer.GetBuildState().Add(LogRepo.VariableAlreadyExists, $"The field '{extractName}' was already extracted.");
                }

                state = _lexer.Next();

                if (state.Token == ')')
                {
                    break;
                }

                ValidateToken(state, ',');
            }
        }

        return extracts.ToArray();
    }

    private ITopLevelExpr ParseConstraint(AccessModifier access)
    {
        int startProgress = _lexer.Progress;

        LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier);
        string constraintName = state.IdentifierStr();

        state = _lexer.Peek();
        var genericArgs = new string[0];

        // The ! is optional in type definitions, but if it's present it must have generic args
        if (state.Token == '!')
        {
            _lexer.Next();
            state = _lexer.Peek();
            if (state.Token != '<')
            {
                _lexer.GetBuildState().Add(LogRepo.UnexpectedToken, $"Unexpected token: {Tokens.ToString(state.Token)}");
            }
        }

        if (state.Token == '<')
        {
            genericArgs = GenericParser.ParseGenericArgumentDefinitions(_lexer) ?? genericArgs;
        }

        state = ValidateToken(_lexer.Next(), '{');
        _lexer.Next();

        var constraintFunctions = new List<ConstraintFunction>();
        while (_lexer.HasNext() && _lexer.Current().Token != '}')
        {
            state = ValidateToken(_lexer.Current(), Tokens.Fn);
            state = _lexer.Next();

            string functionName;
            if (state.Token == Tokens.Operator)
            {
                state = _lexer.Next();
                if (!Tokens.IsValidTokenToOperatorOverload(state.Token))
                {
                    _lexer.GetBuildState().Add(
                        LogRepo.InvalidOperatorOverload,
                        $"Can not operator overload '{Tokens.ToString(state.Token)}'.");
                }

                functionName = $"operator{state.Token}";
            }
            else
            {
                functionName = ValidateToken(state, Tokens.Identifier).IdentifierStr();
            }

            (FunctionArgumentDescription[] args, OptionalFunctionArgumentDescription[] optionalArgs) = ParseFunctionArguments();
            args = [Internals.ContextFunctionArgumentDescription(_lexer.GetBuildState()), ..args];

            if(optionalArgs.Length > 0)
            {
                _lexer.GetBuildState().Add(LogRepo.InvalidFunctionParameter, "Constraint functions cannot have optional parameters.");
            }

            state = _lexer.Current();
            TypeDescription returnType;
            if (state.Token != ';')
            {
                returnType = TypeParser.ReadType(_lexer, _primitives);
                state = _lexer.Next();
            }
            else
            {
                returnType = new TypeDescription(_primitives.Void, _lexer.GetBuildState());
            }

            ValidateToken(_lexer.Current(), ';');
            state = _lexer.Next();

            constraintFunctions.Add(new ConstraintFunction(functionName, returnType, args));
        }

        ValidateToken(_lexer.Current(), '}');


        LexerState[] lexerStates =
        [
            LexerState.SimpleToken(Tokens.Constraint, CodeLocation.None),
            .._lexer.ReadStateBetweenPositions(startProgress, _lexer.Progress)
        ];

        return new ConstraintExpr(
            constraintName,
            genericArgs,
            access,
            constraintFunctions.ToArray(),
            lexerStates,
            _lexer.GetBuildState(),
            _fromLibrary,
            _packageName);
    }

    private IExpr ParseUnsafe()
    {
        BuildState buildState = _lexer.GetBuildState();

        bool valid = true;
        if(_lexer.Peek().Token != '(')
        {
            buildState.Add(
                LogRepo.UnexpectedToken,
                "Expected '(' after 'unsafe' to specify the unsafe flags.");
            valid = false;
        }
        else
        {
            _lexer.Next();
        }

        var unsafeFlag = UnsafeFlag.None;
        while(valid)
        {
            LexerState state = ValidateToken(_lexer.Next(), Tokens.Identifier, false);

            if (state.Token == Tokens.Identifier)
            {
                if (Enum.TryParse(state.IdentifierStr(), out UnsafeFlag currentFlag))
                {
                    unsafeFlag |= currentFlag;
                }
                else
                {
                    buildState.Add(
                        LogRepo.InvalidUnsafeFlag,
                        $"Invalid unsafe flag: '{state.IdentifierStr()}'. Expected 'CallUnsafe', 'PointerCast', 'StructInternals', or 'Default'.");
                }
            }

            state = _lexer.Next();
            if(state.Token == ')')
            {
                break;
            }

            ValidateToken(state, ',');
        }

        ValidateToken(_lexer.Next(), '{');
        BlockExpr body = ParseBlock();

        return new UnsafeExpr(body, unsafeFlag, buildState);
    }

    private IExpr ParseUsing()
    {
        BuildState buildState = _lexer.GetBuildState();

        _lexer.Next();
        IExpr newContext = Parse(out bool _);

        ValidateToken(_lexer.Current(), '{');

        BlockExpr body = ParseBlock();

        return new UsingExpr(newContext, body, buildState);
    }

    private IExpr ParseArrayInit()
    {
        _lexer.Next();

        if(_lexer.Current().Token == ']')
        {
            return ParseEmptyArrayInit();
        }

        IExpr firstExpr = Parse(out bool _);

        if(_lexer.Current().Token == ']')
        {
            _lexer.Next();
            return ArrayDirectInitExpr.ForElements([firstExpr], _lexer.GetBuildState());
        }

        if(_lexer.Current().Token == ';')
        {
            _lexer.Next();
            IExpr elementToCopy = Parse(out _);

            ValidateToken(_lexer.Current(), ']');
            _lexer.Next();
            return new ArrayBulkInitExpr(firstExpr, elementToCopy, _lexer.GetBuildState());
        }

        ValidateToken(_lexer.Current(), ',');
        _lexer.Next();

        (IExpr[] rawArguments, NamedFunctionArgumentDescription[] _) = ParseArguments(']', false);
        IExpr[] arguments = [firstExpr, ..rawArguments];

        ValidateToken(_lexer.Current(), ']');
        _lexer.Next();
        return ArrayDirectInitExpr.ForElements(arguments, _lexer.GetBuildState());
    }

    private IExpr ParseEmptyArrayInit()
    {
        if(_lexer.Next().Token != Tokens.As)
        {
            _lexer.GetBuildState().Add(
                LogRepo.UnexpectedToken,
                "Expected 'as' after empty array initializer to specify the type of the array.");
            return new VoidExpr();
        }

        _lexer.Next();
        TypeDescription castType = TypeParser.ReadType(_lexer, _primitives);
        _lexer.Next();

        return ArrayDirectInitExpr.Empty(castType, _lexer.GetBuildState());
    }

    private IExpr ParseTypeof()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '!');
        ValidateToken(_lexer.Next(), '<');
        _lexer.Next();

        TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

        ValidateToken(_lexer.Next(), '>');
        ValidateToken(_lexer.Next(), '(');
        ValidateToken(_lexer.Next(), ')');
        _lexer.Next();

        return new ReflectionExpr(type, buildState);
    }

    private IExpr ParseSizeof()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '!');
        ValidateToken(_lexer.Next(), '<');
        _lexer.Next();

        TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

        ValidateToken(_lexer.Next(), '>');
        ValidateToken(_lexer.Next(), '(');
        ValidateToken(_lexer.Next(), ')');
        _lexer.Next();

        return new SizeofExpr(type, buildState);
    }

    private IExpr ParseBinaryBitwise(int token)
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();

        IExpr lhs = Parse(out bool _);

        ValidateToken(_lexer.Current(), ',');
        _lexer.Next();

        IExpr rhs = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');
        _lexer.Next();

        return new BinaryBitwiseExpr(lhs, rhs, token, buildState);
    }

    private IExpr ParseBitwiseNot()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();

        IExpr arg = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');
        _lexer.Next();

        return new BitwiseNotExpr(arg, buildState);
    }

    private MetaLogExpr ParseMetaLog(int token)
    {
        BuildState buildState = _lexer.GetBuildState();

        BuildLogLevel? logLevel = token switch
        {
            Tokens.MetaInfo => BuildLogLevel.Info,
            Tokens.MetaWarn => BuildLogLevel.Warn,
            Tokens.MetaError => BuildLogLevel.Error,
            Tokens.MetaLog => null,
            _ => throw new CompilerException($"Unexpected token passed to MetaLogExpr parsing: {Tokens.ToString(token)}."),
        };

        LexerState state = ValidateToken(_lexer.Next(), Tokens.String);
        _lexer.Next();

        return new MetaLogExpr(logLevel, state.String(), buildState);
    }

    private IExpr ParseMetaFunctionName()
    {
        BuildState buildState = _lexer.GetBuildState();
        _lexer.Next();
        return new MetaFunctionNameExpr(buildState);
    }

    private IExpr ParseMetaOs()
    {
        BuildState buildState = _lexer.GetBuildState();
        _lexer.Next();
        return new MetaOsExpr(buildState);
    }

    private DefaultExpr ParseDefault()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '!');
        ValidateToken(_lexer.Next(), '<');
        _lexer.Next();

        TypeDescription type = TypeParser.ReadType(_lexer, _primitives);

        ValidateToken(_lexer.Next(), '>');
        ValidateToken(_lexer.Next(), '(');
        ValidateToken(_lexer.Next(), ')');
        _lexer.Next();

        return new DefaultExpr(type, buildState);
    }

    private DeferExpr ParseDefer(out bool isBlock)
    {
        BuildState buildState = _lexer.GetBuildState();
        _lexer.Next();

        IExpr toRun = Parse(out isBlock);

        if(!isBlock)
        {
            toRun = new BlockExpr([toRun], true, buildState);
        }

        return new DeferExpr(toRun, buildState);
    }

    private MetaCompileFlagExpr ParseMetaCompileFlag()
    {
        BuildState buildState = _lexer.GetBuildState();

        ValidateToken(_lexer.Next(), '(');
        _lexer.Next();

        IExpr name = Parse(out bool _);
        
        ValidateToken(_lexer.Current(), ',');
        _lexer.Next();

        IExpr @default = Parse(out bool _);

        ValidateToken(_lexer.Current(), ')');
        _lexer.Next();

        return new MetaCompileFlagExpr(name, @default, buildState, _compileOptions);
    }

    private ITopLevelExpr ParseGlobalVariable(AccessModifier accessModifier)
    {
        BuildState buildState = _lexer.GetBuildState();
        string name = _lexer.Current().IdentifierStr();

        LexerState state = _lexer.Next();

        TypeDescription type;
        if (state.Token == Tokens.Var)
        {
            buildState.Add(LogRepo.InvalidGlobalVariable, "Global variables cannot use 'var'.");
            type = new TypeDescription(_primitives.Void, buildState);
        }
        else
        {
            ValidateToken(state, Tokens.Identifier);
            type = TypeParser.ReadType(_lexer, _primitives);
        }

        ValidateToken(_lexer.Next(), '=');
        _lexer.Next();

        IExpr value = Parse(out bool _);

        return new GlobalVariableExpr(
            name,
            type,
            accessModifier,
            value,
            buildState,
            _outputType,
            _packageName);
    }

    private IExpr ParseUnary(IExpr expr)
    {
        int tok = _lexer.Current().Token;
        BuildState buildState = _lexer.GetBuildState();

        if (tok == Tokens.PlusPlus)
        {
            return ParseIncrementOrDecrement(expr, buildState, Tokens.PlusPlus);
        }

        if (tok == Tokens.MinusMinus)
        {
            return ParseIncrementOrDecrement(expr, buildState, Tokens.MinusMinus);
        }

        return expr;
    }

    private IExpr ParseIncrementOrDecrement(IExpr expr, BuildState buildState, int tok)
    {
        _lexer.Next();

        return new StoreExpr(
            expr,
            new BinaryExpr(
                expr,
                new IntegerConstantExpr(1, buildState),
                tok == Tokens.PlusPlus ? '+' : '-',
                buildState),
            buildState);
    }

    private IExpr ParseBinOpRhs(int minExprPrec, IExpr lhs)
    {
        while (true)
        {
            int tok = _lexer.Current().Token;

            int peeked = _lexer.Peek().Token;
            if (tok == '<' && peeked == '=')
            {
                tok = Tokens.LessThanOrEqual;
                _lexer.Next();
            }
            else if (tok == '>' && peeked == '=')
            {
                tok = Tokens.GreaterThanOrEqual;
                _lexer.Next();
            }
            else if (tok == '.' && peeked == '.')
            {
                return lhs;
            }
            else if(tok == '[')
            {
                tok = Tokens.EmptyIndex;
            }

            int tokPrec = Tokens.GetTokPrecedence(tok);

            if (tokPrec < minExprPrec)
            {
                return lhs;
            }

            int binOp = tok;
            BuildState buildState = _lexer.GetBuildState();
            _lexer.Next();

            IExpr? rhs = null;
            string? fieldName = null;
            TypeDescription? rhsType = null;
            IExpr[]? args = null;
            bool isSlice = false;
            IExpr? sliceEnd = null;

            if (binOp == '.')
            {
                ValidateToken(_lexer.Current(), Tokens.Identifier);
                fieldName = _lexer.Current().IdentifierStr();
                _lexer.Next();
            }
            else if (binOp == Tokens.As)
            {
                rhsType = TypeParser.ReadType(_lexer, _primitives);
                _lexer.Next();
            }
            else if (binOp == '(')
            {
                (args, NamedFunctionArgumentDescription[] namedArgs) = ParseArguments(')', false);
                if(namedArgs.Length > 0)
                {
                    buildState.Add(LogRepo.InvalidArguments, "Cannot use named arguments with function pointers.");
                }

                ValidateToken(_lexer.Current(), ')');
                _lexer.Next();
            }
            else if (binOp == Tokens.EmptyIndex)
            {
                if (_lexer.Current().Token == ':')
                {
                    isSlice = true;
                    _lexer.Next();
                    if(_lexer.Current().Token != ']')
                    {
                        sliceEnd = Parse(out bool _);
                    }

                    ValidateToken(_lexer.Current(), ']');
                    _lexer.Next();
                }
                else
                {
                    rhs = Parse(out bool _);

                    if(_lexer.Current().Token == ':')
                    {
                        isSlice = true;
                        if (_lexer.Next().Token != ']')
                        {
                            sliceEnd = Parse(out bool _);
                        }
                    }

                    ValidateToken(_lexer.Current(), ']');
                    _lexer.Next();
                }
            }
            else if(binOp != Tokens.PlusPlus && binOp != Tokens.MinusMinus)
            {
                rhs = ParsePrimary(out bool _);
            }

            int currentToken = _lexer.Current().Token;
            int nextPrec = Tokens.GetTokPrecedence(currentToken == '[' ? Tokens.EmptyIndex : currentToken);
            if (tokPrec < nextPrec)
            {
                // Rhs should never be null as '.' has the highest precedence
                rhs = ParseBinOpRhs(
                    tokPrec + 1,
                    rhs ?? throw new CompilerException("Right side wasn't set for binary operation"));
            }

            if(tok == '.')
            {
                lhs = new StructAccessExpr(
                    lhs,
                    fieldName ?? throw new CompilerException("Field name wasn't set for struct access"),
                    buildState);
            }
            else if(tok == '=')
            {
                lhs = new StoreExpr(
                    lhs,
                    rhs ?? throw new CompilerException("Right side wasn't set for binary operation"),
                    buildState);
            }
            else if (binOp == '(' && args != null)
            {
                lhs = new CallExpr(lhs, args, buildState);
            }
            else if (binOp == Tokens.As)
            {
                if (rhsType == null)
                {
                    throw new CompilerException("Type was not set for 'as'");
                }

                lhs = new CastExpr(
                    lhs,
                    rhsType,
                    buildState);
            }
            else if (binOp == Tokens.PlusPlus || binOp == Tokens.MinusMinus)
            {
                int op = binOp == Tokens.PlusPlus ? '+' : '-';
                return new StoreExpr(
                    lhs,
                    new BinaryExpr(
                        lhs,
                        new IntegerConstantExpr(1, buildState),
                        op,
                        buildState),
                    buildState);
            }
            else if (isSlice)
            {
                lhs = new SliceExpr(lhs, rhs, sliceEnd, buildState);
            }
            else
            {
                lhs = new BinaryExpr(
                    lhs,
                    rhs ?? throw new CompilerException("Right side wasn't set for binary operation"),
                    binOp,
                    buildState);

                if(binOp == Tokens.EmptyIndex)
                {
                    lhs = new DereferenceExpr(lhs, buildState);
                }
            }
        }
    }

    private (FunctionArgumentDescription[], OptionalFunctionArgumentDescription[]) ParseFunctionArguments()
    {
        ValidateToken(_lexer.Next(), '(');
        LexerState state = _lexer.Next();

        var args = new List<FunctionArgumentDescription>();
        var optionalArgs = new List<OptionalFunctionArgumentDescription>();
        while (state.Token != Tokens.Eof && state.Token != ')')
        {
            if (state.Token == Tokens.Varargs)
            {
                args.Add(new FunctionArgumentDescription("...", new TypeDescription(_primitives.Void, _lexer.GetBuildState()), true));

                state = _lexer.Next();
                state = ValidateToken(state, ')');
                break;
            }

            state = ValidateToken(_lexer.Current(), Tokens.Identifier);
            string argName = state.IdentifierStr();

            state = _lexer.Next();
            TypeDescription argType = TypeParser.ReadType(_lexer, _primitives);
            state = _lexer.Next();

            if (state.Token == '=')
            {
                state = _lexer.Next();
                IExpr defaultValue = Parse(out bool _);
                optionalArgs.Add(new OptionalFunctionArgumentDescription(argName, argType, defaultValue));
                state = _lexer.Current();
            }
            else
            {
                bool isVarargs = false;
                if (state.Token == Tokens.Varargs)
                {
                    isVarargs = true;
                    state = _lexer.Next();
                }

                args.Add(new FunctionArgumentDescription(argName, argType, isVarargs));

                if (isVarargs)
                {
                    state = ValidateToken(state, ')');
                    break;
                }
            }

            if (state.Token == ',')
            {
                state = _lexer.Next();
                continue;
            }

            state = ValidateToken(state, ')');
        }

        state = _lexer.Next();

        return (args.ToArray(), optionalArgs.ToArray());
    }

    private LexerState ValidateToken(LexerState state, int expected, bool shouldInsertSubstitute = true)
    {
        return ParsingUtility.ValidateToken(_lexer, state, expected, shouldInsertSubstitute);
    }
}
