..\Compiler\Raptor.Console\bin\Debug\net11.0\Raptor.Console.exe -outputName:internals -outputType:Lib -noInternals -noStandardLibrary -noUnsafeExtern Context.raptor String.raptor Reflection.raptor Allocators.raptor Panic.raptor Externs.raptor List.raptor CommandLine.raptor Maybe.raptor Result.raptor HashCodes.raptor Meta/Meta.raptor Meta/Analysis.raptor IO.raptor TargetPlatform.raptor

copy "bin\internals.lib" "../Compiler/Raptor.Compilation/internals.lib" /Y
copy "bin\internals.raptormanifest" "../Compiler/Raptor.Compilation/internals.raptormanifest" /Y

pause