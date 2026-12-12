namespace Raptor.Compilation.Lexing;

public static class Tokens
{
    public const int Eof = -1;

    public const int Identifier = -2;
    public const int Number = -3;
    public const int String = -4;

    public const int Extern = -10;
    public const int Mut = -11;
    public const int Var = -12;

    public const int Module = -20;
    public const int Using = -21;
    public const int Struct = -22;
    public const int Pub = -23;
    public const int Get = -24;
    public const int Export = -25;
    public const int Enum = -26;
    public const int Constraint = -27;
    public const int Fn = -28;

    public const int Return = -30;
    public const int Continue = -31;
    public const int Break = -32;
    public const int Panic = -33;

    public const int True = -40;
    public const int False = -41;

    public const int As = -50;
    public const int EqualsCheck = -51;
    public const int NotEqualsCheck = -52;
    public const int LessThanOrEqual = -53;
    public const int GreaterThanOrEqual = -54;
    public const int PlusEqual = -55;
    public const int MinusEqual = -56;
    public const int MultiplyEqual = -57;
    public const int DivideEqual = -58;

    public const int And = -60;
    public const int Or = -61;

    public const int If = -70;
    public const int Else = -71;
    public const int While = -72;
    public const int For = -73;
    public const int In = -74;
    public const int Switch = -75;
    public const int Case = -76;
    public const int Default = -77;
    public const int Where = -78;
    public const int Defer = -79;

    public const int PlusPlus = -80;
    public const int MinusMinus = -81;
    public const int EmptyIndex = -82;
    public const int DoubleColon = -83;

    public const int Unsafe = -90;
    public const int Operator = -91;
    public const int Varargs = -92;

    public const int Typeof = -100;
    public const int Sizeof = -101;

    public const int MetaInfo = -110;
    public const int MetaWarn = -111;
    public const int MetaError = -112;
    public const int MetaLog = -113;
    public const int MetaFunctionName = -114;
    public const int MetaIf = -115;
    public const int MetaElse = -116;
    public const int MetaCompileFlag = -117;
    public const int MetaOs = -118;

    public const int BitAnd = -120;
    public const int BitOr = -121;
    public const int BitXor = -122;
    public const int BitNot = -123;
    public const int BitShiftLeft = -124;
    public const int BitShiftRight = -125;

    // Higher number means it has tighter binding
    private static readonly Dictionary<int, int> BinopPrecedence = new()
    {
        {'=', 1},
        {PlusEqual, 1},
        {MinusEqual, 1},
        {MultiplyEqual, 1},
        {DivideEqual, 1},
        {Or, 2},
        {And, 3},
        {EqualsCheck, 4},
        {NotEqualsCheck, 4},
        {'<', 5},
        {'>', 5},
        {LessThanOrEqual, 5},
        {GreaterThanOrEqual, 5},
        {'+', 6},
        {'-', 6},
        {'*', 7},
        {'/', 7},
        {'%', 7},
        {As, 8},
        {PlusPlus, 9},
        {MinusMinus, 9},
        {'.', 10},
        {EmptyIndex, 10},
        {'(', 10},
    };

    public static string ToString(int tok)
    {
        switch (tok)
        {
            case Eof:
                return "EOF";
            case Identifier:
                return "identifier";
            case Number:
                return "number";
            case String:
                return "string";
            case Extern:
                return "extern";
            case Mut:
                return "mut";
            case Module:
                return "module";
            case Using:
                return "using";
            case Struct:
                return "struct";
            case Return:
                return "return";
            case True:
                return "true";
            case False:
                return "false";
            case As:
                return "as";
            case Pub:
                return "pub";
            case Get:
                return "get";
            case Export:
                return "export";
            case If:
                return "if";
            case Else:
                return "else";
            case For:
                return "for";
            case In:
                return "in";
            case EqualsCheck:
                return "==";
            case NotEqualsCheck:
                return "!=";
            case LessThanOrEqual:
                return "<=";
            case GreaterThanOrEqual:
                return ">=";
            case PlusEqual:
                return "+=";
            case MinusEqual:
                return "-=";
            case MultiplyEqual:
                return "*=";
            case DivideEqual:
                return "/=";
            case And:
                return "and";
            case Or:
                return "or";
            case PlusPlus:
                return "++";
            case MinusMinus:
                return "--";
            case While:
                return "while";
            case Continue:
                return "continue";
            case Break:
                return "break";
            case Switch:
                return "switch";
            case Case:
                return "case";
            case Default:
                return "default";
            case Enum:
                return "enum";
            case Unsafe:
                return "unsafe";
            case Where:
                return "where";
            case Constraint:
                return "constraint";
            case Panic:
                return "panic";
            case Operator:
                return "operator";
            case EmptyIndex:
                return "[]";
            case Fn:
                return "fn";
            case Varargs:
                return "...";
            case DoubleColon:
                return "::";
            case Typeof:
                return "typeof";
            case MetaInfo:
                return "#info";
            case MetaWarn:
                return "#warn";
            case MetaError:
                return "#error";
            case MetaLog:
                return "#log";
            case MetaFunctionName:
                return "#function";
            case MetaIf:
                return "#if";
            case MetaElse:
                return "#else";
            case Sizeof:
                return "sizeof";
            case BitAnd:
                return "bitAnd";
            case BitOr:
                return "bitOr";
            case BitXor:
                return "bitXor";
            case BitNot:
                return "bitNot";
            case BitShiftLeft:
                return "bitShiftLeft";
            case BitShiftRight:
                return "bitShiftRight";
            case Var:
                return "var";
            case Defer:
                return "defer";
            case MetaCompileFlag:
                return "#compileFlag";
            case MetaOs:
                return "#os";
            default:
                return ((char)tok).ToString();
        }
    }

    public static int GetTokPrecedence(int tok)
    {
        if (!BinopPrecedence.TryGetValue(tok, out int tokPrec) || tokPrec <= 0)
        {
            return -1;
        }

        return tokPrec;
    }

    // If updating here, should also update FunctionExpr.IsOperatorOverload
    public static bool IsValidTokenToOperatorOverload(int token)
    {
        switch (token)
        {
            case '+':
            case '-':
            case '*':
            case '/':
            case EqualsCheck:
            case EmptyIndex:
                return true;

            default:
                return false;
        }
    }

    public static bool IsCompoundAssignment(int token)
    {
        return token == PlusEqual || token == MinusEqual || token == MultiplyEqual || token == DivideEqual;
    }
}
