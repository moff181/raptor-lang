# Raptor

## Overview
Raptor is a high performance systems language, using manual memory management, designed for:
* Speed
* Robustness
* Enjoyability

Raptor is designed to strongly support [metaprogramming](#meta-program), but this is not yet fully built.

Windows and Linux (x86-64) are supported. There are still lots of bugs and issues to address, as well as improvements to be made.

## Quick Start
Download the latest release for your platform, extract it, and add the directory to your $PATH. See [Requirements](#requirements) for anything you need to have installed first.

* `raptor /new <projectName> <exe/lib>` - creates a new project in a new folder
* `cd <projectName>` - move into the new directory
* `raptor /meta Meta.raptor` - run the compiler, creating your output exe/lib in the `bin` folder

`Meta.raptor` controls the project and compile settings, while the other file acts as a starting point for your source code.

To setup syntax highlighting in VS Code, see [raptor-vscode](raptor-vscode).

## Requirements
The release includes the compiler, its LLVM dependency, and the internals and standard libraries.

### Windows
The linker (`lld-link`) and library tool (`llvm-lib`) are included, but the C standard library is not. Install the [Visual Studio Build Tools](https://visualstudio.microsoft.com/downloads/#build-tools-for-visual-studio-2022) with the "Desktop development with C++" workload, which provides the C runtime libraries (`libcmt`, `libvcruntime` and `libucrt`).

### Linux
The compiler links using tools from your system, which are not included in the release:
* A C compiler (`cc`, such as gcc or clang), used to link executables. Set `$CC` to use a different one.
* `ar` (from binutils), used to create libraries. Set `$AR` to use a different one.
* `libz` and `libncursesw`, which are already installed on most systems.

On Ubuntu/Debian, `sudo apt install build-essential` provides everything needed.

## Primitive Types
| Type | Description                      |
|------|----------------------------------|
| bool | A true/false value. 1 byte.      |
| i8   | A 1 byte, signed integer value.  |
| i16  | A 2 byte, signed integer value.  |
| i32  | A 4 byte, signed integer value.  |
| i64  | An 8 byte, signed integer value. |
| f32  | A 4 byte floating point value.   |
| f64  | An 8 byte floating point value.  |
| void | Represents the absence of data.  |

## Number Literals
Integer literals can be written in decimal, hexadecimal (prefixed with `0x`) or binary (prefixed with `0b`). Hex digits are case insensitive.
```
dec i32 = 18;
hex i32 = 0x12;
bin i32 = 0b010010;
neg i32 = -0xFF;
```

Integer literals must fit in an `i32`, so the largest hex literal is `0x7FFFFFFF`.

## Strings
String literals are declared using `"My string here"`.
```
str string = "Hello, world!";
```

The `CStr` function exists to allow strings to be converted to a format compatible with C.
```
str string = "Test";
cStr i8* = CStr(str);
```

Strings are stored as UTF-8, but the functions associated with them are currently ASCII only.

## Operators
| Precedence | Operators                     | Description                                                                                                                                             |
|------------|-------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------|
| 10         | ()<br/>[]<br/>.               | Call<br/>Index<br/>Access                                                                                                                               |
| 9          | ++<br/>--                     | Increment<br/>Decrement                                                                                                                                 |
| 8          | as                            | Cast                                                                                                                                                    |
| 7          | /<br/>*<br/>%                 | Divide<br/>Multiply<br/>Modulo                                                                                                                          |
| 6          | +<br/>-                       | Add<br/>Subtract                                                                                                                                        |
| 5          | <<br/>><br/><=<br/>>=<br/>    | Less Than<br/>Greater Than<br/>Less Than Or Equal To<br/>Greater Than Or Equal To                                                                       |
| 4          | ==<br/>!=                     | Equals<br/>Not Equals                                                                                                                                   |
| 3          | and                           | Boolean and (short circuits)                                                                                                                                             |
| 2          | or                            | Boolean or (short circuits)                                                                                                                                              |
| 1          | =<br/>+=<br/>-=<br/>*=<br/>/= | Assignment<br/>Addition compound assignment<br/>Subtraction compound assignment<br/>Multiplication compound assignment<br/>Division compound assignment |

`x += 5` is strictly equal to `x = x + 5`, and this holds for all compound assignment operators.

`x++` is strictly equal to `x += 1`, and `x--` is strictly equal to `x -= 1`. There is no special logic for the order of evaluation, so these are evaluated before (for example) being passed into a function argument. There is no equivalent of `++x` or `--x`.
```
fn Main()
{
  x i32 mut = 0;

  // 1 (0 + 1) is passed through as the argument here
  DoThing(x++);

  // 2 (1 + 1) is passed through as the argument here
  DoThing(x++);

  // 1 (2 - 1) is passed through as the argument here
  DoThing(x--);
}
```

## Functions
### Basic Functions
Functions are defined with the `fn` keyword. The format is `fn name(arg1Name Arg1Type, arg2Name Arg2Type) ReturnType`.

The following takes in 2 numbers, adds them, and then returns the result. The value provided to `return` must match the return type of the function. All code paths must return a value.
```
fn Add(x i32, y i32) i32
{
  return x + y;
}
```
If you do not need to return a value from your function, the return type can be omitted. In this instance, you do not need to explicitly `return` unless you want to exit from a function early.
```
fn NoValueReturned()
{
  ...
  // Return is inferred at the end.
}
```

Neither parameters to functions nor return types can not be declared as [mut](#mutability).

To call a function, the format is `FunctionNameToCall(arg1, arg2)`.
```
fn Add(x i32, y i32) i32
{
  return x + y;
}

fn MyOtherFunction()
{
  // Call the above function. The types of the arguments must match the parameter types in the definition.
  Add(1, 2);
}
```

Arguments are passed as shallow copies.

### Main
`Main` is a special function. For EXEs, a function called `Main` in a module called `Main` serves as the entry point to the application. `Main` can not be defined in libraries. `Main` can have no parameters, or take in command line arguments as a [string](#strings) [slice](#arrays-and-slices). E.g.
```
// No command line arguments
fn Main()
{ ... }

// Command line arguments available in 'args'
fn Main(args string[])
```

### Function Overloading

Functions can be overloaded, with the correct function to call determined at compile time. Overloading is not available for `extern` functions, due to the C ABI design.
```
fn MyThing(x i32)
{ }

fn MyThing(x i32, y i32)
{ }

fn MyThing(x f32)
{ }
```

### Externs
To reference a function from a C library, you can use the `extern` keyword instead of `fn`. These have the same syntax as standard functions, except there is no body and the declaration must be followed by a semicolon.
```
extern printf(str i8*);

fn Main()
{
  printf(CStr("Hello, world!\n");
}
```

### Variadic arguments
Functions can take in variadic arguments. For `extern` functions, no type should be provided for these. For standard Raptor functions, this must be typed as [slice](#arrays-and-slices).
```
extern printf(str i8*, ...);

fn DoSomething(manyArgs i32[])
{ ... }

fn Main()
{
  printf(CStr("%d, %f, %d\n"), 5, 5.2, 6);
  DoSomething(1, 2, 3, 4);
}
```

### Default values
Default values can be provided for functions parameters. If no value is provided by the caller, then the default value will be used instead.
```
fn Main()
{
  DoThing(5, y: 6);
  DoThing(5);
}

fn DoThing(x i32, y i32 = 5)
{
  ...
}
```

Default values must be known at compile time. The exception to this is that, since the compiler knows all functions have the context available, you can do a single level context access for a default parameter.
```
fn DoThing(alloc Allocator = context.globalAllocator)
{
  ...
}
```

For the caller:
* Parameters with default values must be prefixed with the name.
* Parameters with default values are not evaluated based on any position - only the name.

## Variables

### Basic Variables

Variables can be declared using the format `name Type;` or `name Type = value;`
```
fn Main()
{
  x i32 = 5;

  y i32;
  y = 6;

  z i32 = x + y;
}
```

Variables are strongly, statically typed. They are [immutable](#mutability) by default.

Variables must be assigned a value before they can be used.

All variables assignments are just shallow copies.

### Var

The type can be statically inferred using the `var` keyword. A value must be provided at the time of declaration to use this.
```
fn Main()
{
  // x is inferred to be an i32
  x var = 10;

  // y is inferred to be a bool
  y var = AFunctionThatReturnsFalse();

  // This would be a compile error, as the value is not provided as part of the declaration
  // z var;
  // z = 10;
}
```

### Global Variables
You can declare a global variable, which will automatically be in scope in all functions with access to that [module](#modules). Local variables take precedence of global variables.

Global variables must be [immutable](#mutability).

Global variables must be known at compile time.

## Pointers
Pointers are simply memory addresses. These are denoted in Raptor like:
```
// A pointer to an i32
x i32*;

// A pointer to a string
str string*;

// A pointer to a pointer of an i32
doublePtr i32**;
```

You use the `&` operator to take the address of a variable. This can only be applied to expressions that have a memory address associated with them, such as variables.
```
x i32 = 5;
ptr i32* = &x;
```

You can dereference a pointer using the `*` operator.
```
x i32 = 5;
ptr i32* = &x;
y i32 = *ptr;
```

There is no pointer arithmetic - this is instead handled through [slices](#arrays-and-slices).

## If
An `if` statement takes in a boolean expression, and only runs the following block if that condition is `true`.
```
x i32 = 5;

if(x == 5)
{
  printf(CStr("x equals 5"));
}
```

This can be paired with an `else` statement, which will only run if the previous `if` did not.
```
x i32 = 6;

if(x == 5)
{
  printf(CStr("x equals 5"));
}
else
{
  printf(CStr("x does not equal 5"));
}
```

You can use chains of `else if` to conditionally run blocks, only if all the previous blocks did not run. These can optionally be followed by an `else` block.
```
x i32 = 6;

if(x == 5)
{
  printf(CStr("x equals 5"));
}
else if(x == 6)
{
  printf(CStr("x equals 6"));
}
else
{
  printf(CStr("x does not equal 5 or 6"));
}
```

The brackets and braces are mandatory.

## Loops

### For
`for` loops are the most concise way to do simple loops. The format is:
```
for (variableName in start..end)
{
  // Code to run each iteration
}
```

The brackets and braces are mandatory.

`start` is inclusive and `end` is exclusive.

E.g.
```
x i32 = 5;
for (i in 0..x)
{
  // This would run 5 times, with i starting at 0 and ending at 4.
}
```

`for` loops always increment by one.

The direction of the increment (i.e. whether it counts up or down) is determined at runtime, based on the initial start and end values. E.g. the below would count down instead of up.
```
for (i in 5..0)
{
  // This would run 5 times, with i starting at 5 and ending at 1.
}
```

### While
`while` loops are more flexible than for loops, but are a bit more manual to write. They take in a boolean expression which is reevaluated at the beginning of each loop.

The brackets and braces are mandatory.

```
i i32 = 0;
while(i < 5)
{
  // This would run 3 times, with i being 0, 2, and 4.
  i += 2;
}
```

### Break
The `break` keyword allows you to exit a loop early. It can be used with both `for` and `while` loops.

```
// This would print 'Start' 4 times and 'End' 3 times, as the loop exits early when i equals 3.
for(i in 0..5)
{
  printf(CStr("Start\n"));

  if(i == 3)
  {
    break;
  }

  printf(CStr("End\n"));
}
```

### Continue
The `continue` keyword allows you to exit the **current iteration** of a loop early. It can be used with both `for` and `while` loops.

```
// This would print 'Start' 5 times and 'End' 4 times, as the code goes back to the start of the loop early when i equals 3.
for(i in 0..5)
{
  printf(CStr("Start\n"));

  if(i == 3)
  {
    continue;
  }

  printf(CStr("End\n"));
}
```

## Switch
`switch` statements allow for conditional branching on specific types, with speed advantages over long `else if` chains.

The brackets and braces are mandatory.

Only integer types and [enums](#enums) are valid to use. A single level pointer to an integer or enum is valid, and will be automatically dereferenced.

Different values are labeled with the `case` keyword, followed by the value, followed by a colon. A `default` block can be added to handle any values which don't match a declared `case` block. `default` blocks must be declared as the last item.

```
x i32 = 2;
switch (x)
{
  case 1:
    printf(CStr("One\n"));
  case 2:
    // This is the block that is run, since x = 2
    printf(CStr("Two\n"));
  default:
    printf(CStr("Something else\n"));
}
```

`switch` statements must handle all possible values, either by explicitly declaring a `case` for all possible values or by having a `default` block.

### Falling Through
You do not need to explicitly `break` at the end of a block - `break` is specifically reserved for interacting with loops and has no impact of `switch` statements.

Blocks with any code inside will not fall through into other blocks; blocks with no code inside will fall through into the subsequent block. You cannot fall through into a `default` block.

```
switch (x)
{
  // 1 has an empty block as its body. This counts as having a body and therefore this will not fall through
  case 1:
    {}

  // 2 falls through into 3
  case 2:
  case 3:
    printf(CStr("Two or three\n"));

  // 4 and 5 both fall through into 6
  case 4:
  case 5:
  case 6:
    printf(CStr("Four, five, or six\n"));
  
  default:
    printf(CStr("Something else\n"));
}
```

## Structs
Structs allow you to create custom data types.
```
struct A
{
  x i32;
  y bool;
  z B;
}

struct B
{
  x f32;
  y f32;
}
```

Structs cannot contain themselves directly or indirectly, but can contain pointers to themselves.
```
struct A
{
  // Invalid as A contains itself
  val A;
}

struct B
{
  // Valid as B only contains a pointer
  val B*;
}
```

### Quick Definition

There's also a quicker way to define structs.
```
struct Vec2(x i32, y i32);
```

With this syntax:
* All the fields are public.
* [Operator overloads](#operator-overloading) are allowed by adding a body.
* You can't mix-and-match the syntax, with some fields in the body and some in brackets.

### Initialisation

Structs can be initialised by declaring the type followed by braces containing the fields in the type. All fields must be initialised.
```
struct A
{
  x i32;
  y i32;
}

fn Main()
{
  // Valid as all fields are initialised
  a1 A = A { x: 5, y: 10 };

  // Invalid as y is not initialised
  a2 A = A { x: 5 };
}
```

You can also copy data over for any unspecified fields from another instance of the same type using the `..` operator.
```
struct B
{
  x i32;
  y i32;
  z i32;
}

fn Main()
{
  b1 B = B { x: 5, y: 10, z: 15 };

  // Copies over b1.x and b1.z
  b2 B = B { y: 11, ..b1 };
}
```

### Access

The fields inside structs can be accessed using the `.` operator. This can be chained for nested structs.
```
struct A
{
  val1 i32;
  val2 B;
}

struct B
{
  y bool;
}

fn Main()
{
  a A = A { val1: 5, val2: B { x: true } };

  x i32 = a.val1;
  y bool = a.val2.y;
}
```

When using the `.` operator with a pointer, the compiler will automatically apply one level of dereferencing.
```
struct A
{
  x i32;
}

fn Main()
{
  a A = A { x: 5 };
  ptr A* = &a;
  x i32 = ptr.x;
}
```

### Default Values

You can provide default values for struct fields. These will be used when a value for that field is not provided in a struct initialiser.

```
module Main;

extern printf(str i8*, ...);

fn Main()
{
    // Since all the fields on Vec2 have defaults, the initialiser can be empty
    v2 Vec2 = Vec2{};

    // z doesn't have a default value so must be provided. x has a default value but one can be provided anyway
    v3 Vec3 = Vec3{ x: 5, z: 7 };
}

struct Vec2
{
    x i32 = 0;
    y i32 = 0;
}

// The same rules apply for short-hand syntax
// Z is not optional, but the other values are
struct Vec3(x i32 = 0, y i32 = 0, z i32);
```

When using the `..` operator, that will take preference over default values.

Default values must be known at compile time.

### Internals
Structs are not packed.

The compiler does no work to optimise the order fields are stored internally, which means the ordering of the fields can cause changes in the size of the type due to alignment logic.

An empty struct takes up zero bytes of memory.

## Enums
Basic enums allow you to create limited lists of allowed values in a custom type. They are backed by i32 values.

Enum values are separated by commas, and you can optionally have a trailing comma after the last value. You can optionally define the specific integer value to use as the back value.
```
enum Test
{
  One = 1,
  Two = 2,
}

enum Test2
{
  A,
  B
}
```

An enum must have at least one possible value.

To initialise an enum you use the `::` operator.
```
enum A
{
  Val1,
  Val2,
}

fn Main()
{
  a A = A::Val2;
}
```

### Simple Enums + Switch
To ensure all possible scenarios are handled when dealing with enums, you have to check the value with a [switch statement](#switch). The same rules for handling all values and falling through apply.

In a switch case, you signal that you're dealing with an enum by prefixing the enum value name with a `.`
```
enum Test
{
  A,
  B,
  C,
}

fn Main()
{
  test Test = Test::A;

  switch(test)
  {
    case .A:
      printf(CStr("A"));
    case .B:
      printf(CStr("B"));
    default:
      printf(CStr("Something else"));
  }
}
```

### Tagged Unions
Enums can also function as tagged unions, where each variant contains a different possible set of inner values.

You can turn your enum into a tagged union by putting a set of fields after the variant name. You can still optionally declare the underlying integer backing value for the enum.

```
enum Test
{
  One { x i32, y i32 },
  Two { b bool },
}
```

Similar to [structs](#structs), an enum cannot contain itself directly or indirectly (but can via a pointer).

You can extract the values from a tagged union using a switch statement, by putting a set of variable names for each extract after the label in the case. The number of extracts must match the number of fields for the variant, and the type for each extract is automatically inferred by the compiler.

```
enum Test
{
  One { x i32, y i32 },
  Two { b bool },
}

fn Main()
{
  test Test = Test::One { x: 1, y: 2 };

  switch(test)
  {
    case .One(x, y):
      printf(CStr("%d, %d\n"), x, y);
      
    case .Two(myBoolValue):
      if(myBoolValue)
      {
        printf(CStr("true\n"));
      }
      else
      {
        printf(CStr("false\n"));
      }
  }
}
```

## Mutability

### Variables
Variables in Raptor are immutable by default. To declare a variable as mutable, you have to mark the type with the `mut` keyword.

```
// This would be a compile error because x is not marked as mutable
x i32 = 5;
x = 6;

// This is allowed because y is marked as mutable
y i32 mut = 10;
y = 11;
```

### Pointers
When working with pointers, if you want the pointer itself (not the value it points to) to be mutable, then you put that after the `*`.
```
// This is allowed as xPtr is mutable
x1 i32 = 5;
y1 i32 = 6;
x1Ptr i32* mut = &x1;
x1Ptr = &y1;

// This would be a compile error because xPtr is not mutable
x2 i32 = 5;
y2 i32 = 6;
x2Ptr i32* = &x2;
x2Ptr = &y2;
```

You can annotate the interior type as mutable. You can not make a mutable pointer to an immutable variable.
```
// You can take a mutable pointer to x here because x is itself mutable.
// The value pointed at can be mutated via the pointer
x1 i32 mut = 5;
x1Ptr i32 mut* = &x1;
*x1Ptr = 6;

// This would be a compile error because you're trying to make a mutable pointer to an immutable variable
x2 i32 = 5;
x2Ptr i32 mut* = &x2;
*x2Ptr = 6;

// This would be a compile error because, even though x3Ptr is mutable, but the interior of the pointer is not mutable.
x3 i32 mut = 5;
x3Ptr i32* mut = &x3;
*x3Ptr = 6;
```

### Structs
For a variable of a [struct](#structs), the fields inside the struct have the same mutability as the variable - if your struct variable is mutable then you can mutate the fields; if your struct variable is immutable then you can't mutate the fields.

```
struct A
{
  x i32;
  y B;
}

struct B
{
  val bool;
}

fn Main()
{
  // This would be a compile error as the fields share the immutability of the variable
  a A = A { x: 5, y: B { val: false } };
  a.x = 6;
  a.y.val = true;

  // This is allowed because b is declared as mutable.
  b A mut = A { x: 5, y: B { val: false } };
  b.x = 6;
  b.y.val = true;
}
```

The interior mutability of a pointer is not tied to the mutability of the containing variable, so the value pointed to by an `i32 mut*` can still be modified even if the variable it's stored in is immutable. In other words, the immutability rules only apply to the memory footprint of the variable, not to any other bits of memory that it points to.

```
struct A
{
  x i32*;
}

struct B
{
  x i32 mut*;
}

fn Main()
{
  x i32 mut = 5;
  y i32 mut = 6;

  // This isn't allowed as a1.x is an i32* instead of an i32 mut*.
  a1 A = A { x: &x };
  *(a1.x) = 6;

  // This isn't allowed as a2 is immutable
  a2 A = A { x: &x };
  a2.x = &y;

  // This is allowed as a3 is mutable
  a3 A mut = A { x: &x };
  a3.x = &y;

  // This is allowed as b1.x is an i32 mut* 
  b1 B = B { x: &x };
  *(b1.x) = 6;

  // This isn't allowed as b2 is immutable
  b2 B = B { x: &x };
  b2.x = &y;

  // This is allowed as b3 is mutable
  b3 B mut = B { x: &x };
  b3.x = &y;
}
```

You can mark struct fields as explicitly mutable in the struct declaration, but that doesn't actually do anything as the immutability restriction is applied when the struct is accessed.

### Enums
For tagged unions, the interior values are always immutable. Declaring a variable as `mut` only allows you to reassign the entire variable - not change parts inside it.

### Function Parameters
Function parameters are always immutable.

## Modules
Every file has to declare a `module` declaration at the top. Each file can only have one module declaration.
```
module MyProject.Stuff;
```

Modules are hierarchical. For example, 'MyProject.Stuff' and 'MyProject.SomethingElse' are totally different from the perspective of the compiler, but submodules like 'MyProject.Stuff.A' are counted as being within 'MyProject.Stuff' for the sake of privacy evaluations. Submodules must still have an explicitly using on their parent modules.

The `Main` entrypoint function and [meta-program](#meta-program) have to be declared in a module called `Main`. With the exception of `Main` your module has to begin with the name of your package/application.

To import another module, you can use the `using` keyword followed by the name of the module.
```
module MyProject.Stuff;

using MyProject.OtherStuff;
using SomeLibrary.Something.Something;
```

### Top Level Items
Functions, structs, and enums are all private by default and can only be used inside the declaring module. You can use the `pub` keyword To expose them to other modules. This also applies to [constraints](#constraints).

```
// File 1
module A;

struct MyPrivateStruct
{ }

enum MyPrivateEnum
{ 
  One
}

fn MyPrivateFunction()
{
  // This is fine because MyPrivateStruct and MyPrivateEnum are in the same module as the code using them
  mps MyPrivateStruct = MyPrivateStruct{};
  mpe MyPrivateEnum = MyPrivateEnum::One;
}

pub struct MyPublicStruct
{ }

pub enum MyPublicEnum
{ 
  One
}

pub fn MyPublicFunction()
{
  // This is fine because MyPrivateStruct and MyPrivateEnum are in the same module as the code using them
  mps MyPrivateStruct = MyPrivateStruct{};
  mpe MyPrivateEnum = MyPrivateEnum::One;
}

// File 2
module B;

using A;

fn Example()
{
  // This would be a compile error as MyPrivateStruct, MyPrivateEnum, and MyPrivateFunction are private in a different module
  mps1 MyPrivateStruct = MyPrivateStruct{};
  mpe1 MyPrivateEnum = MyPrivateEnum::One;
  MyPrivateFunction();

  // This is fine as MyPublicStruct, MyPublicEnum, and MyPublicFunction are public
  mps2 MyPublicStruct = MyPublicStruct{};
  mpe2 MyPublicEnum = MyPublicEnum::One;
  MyPublicFunction();
}
```

### Structs
The fields within structs are restricted to the declaring module by default, even within public structs. This can be controlled by putting `pub` or `get` before the field declaration.

* `pub` makes a field fully accessible, to the same extent as if the declaration module was using it
* `get` makes a field accessible to read, but it cannot be mutated outside of the declaring module
* No access modifier means that the field is fully blocked outside the declaring module, but it can be read and mutated as usual within the declaring module

Structs with private fields can not be initialised outside the declaring module.

```
module A;

pub struct Example
{
  pub x i32;
  get y i32;
  z i32;
}

pub fn GetExample(x i32, y i32, z i32) Example
{
  return Example { x: x, y: y, z: z };
}

module B;

using A;

fn MyFunc()
{
  // This is not allowed because Example has a private field
  example1 Example = Example { x: 5, y: 10, z: 15 };

  example2 Example = GetExample(1, 2, 3);
  x i32 = example2.x; // This is allowed because x is pub
  y i32 = example2.y  // This is allowed because y is get
  z i32 = example2.z  // This is not allowed because z is private

  // This is fine as GetExample is initialising the variable
  example3 Example mut = GetExample(5, 10, 15);
  example3.x += 1;  // This is allowed because x is pub and example3 is mutable
  example3.y += 1;  // This is not allowed because example3.y is get
  example3.z += 1;  // This is not allowed because example3.z is private
}
```

## Generics

Generics allow you to write a piece of code once to work with multiple different types.

Generic arguments must be a comma separated list of types surrounded by `!<` and `>`. The `!` is required to signal to the compiler that it's a generic instead of simple less than or greator than operators, although the compiler can infer it in certain scenarios where it knows that standard operators are invalid.

Generic arguments can not be marked with `mut`.

### Structs
Generic structs are declared as below, where T will be substituted at compile time for the provided type(s):
```
struct Test!<T>
{
  x T;
}
```

You can use a generic struct using the below syntax:
```
a Test!<i32> = Test!<i32> { x: 5 };
b Test!<Test<i32>*> = Test!<Test<i32>*> { x: &a };
```

The same rules apply to generic structs as normal structs. The compiler will validate a generic struct on its own and does not need to wait for the type to be used to detect issues.

### Enums
Generic enums are declared as below, where T will be substituted at compile time for the provided type(s):
```
enum Test!<T>
{
  One { x T },
}
```

You can use a generic enum using the below syntax:
```
a Test!<i32> = Test!<i32>::One { x: 5 };
b Test!<Test<i32>*> = Test!<Test<i32>*>::One { x: &a };
```

The same rules apply to generic enums as normal enums. The compiler will validate a generic enum on its own and does not need to wait for the type to be used to detect issues.

### Functions
Generic functions are declared as below, where T will be substituted at compile time for the provided type(s):
```
fn Identity!<T>(val T) T
{
  return val;
}
```

You can use a generic function using the below syntax:
```
x i32 = Identity!<i32>(5);
y bool = Identity!<bool>(true);
```

The same rules apply to generic functions as normal functions. The compiler will validate a generic function on its own and does not need to wait for the function to be used to detect issues.

### Constraints
Sometimes you may want to restrict what types can be used with a generic. Constraints take in a list of types and enforce that certain behaviour exists for them when you try to use a generic.

Constraints can be added by adding a `where` clause before the body of the declaration - additional constraints should be comma separated.

```
struct TestStruct!<T> where addable<T>
{}

enum TestEnum!<T> where addable<T>
{
  One,
}

fn TestFunc!<T>() where addable<T>
{}
```

Here is a list of all the constraints built into the language, tied to arithmetic and [operator overloading](#operator-overloading):
* `addition<T1, T2, R>` - `T1 + T2` must return `R`
* `subtraction<T1, T2, R>` - `T1 - T2` must return `R`
* `multiplication<T1, T2, R>` - `T1 * T2` must return `R`
* `division<T1, T2, R>` - `T1 / T2` must return `R`
* `index<T1, T2, R>` - `T1[T2]` must return `R`
* `comparison<T>` - `T == T` and `T != T` must exist for the type (returning a `bool`).

You can also define your own custom constraints, which require that certain functions exist for the given types. Custom constraints are defined as a list of function signatures without bodies. Any attempt to use the struct/enum/function with a constraint must be able to find valid implementations of all the functions defined in the constraint.
```
constraint Printable!<U>
{
	fn Print(val U*);

	fn Print(val1 U*, val2 U*);
}

struct Wrapper!<T> where Printable<T>
{
  x T;
}

fn Main()
{
  // This is allowed as Print(i32*) and Print(i32*, i32*) exist
  w1 Wrapper!<i32> = Wrapper!<i32> { x: 5 };

  // This would be a compile error, as Print(bool*) and Print(bool*, bool*) do not exist
  w2 Wrapper!<bool> = Wrapper!<bool> { x: false };
}

fn Print(x i32*)
{
  // Print x
}

fn Print(x i32*, y i32*)
{
  // Print x and y
}
```

## Function pointers
Function pointers allow you to treat functions as variables and create a level of indirection in the functions you call.

Function pointers use the same syntax as [generics](#generics), with the special type `fn`. The parameter types are listed in order within generic arguments, with the return type at the end. You call a function pointer using the same syntax as calling a standard function.
```
fn A()
{
  func fn!<i32, bool> = IsEven;

  result bool = Result(5);
}

fn IsEven(x i32) bool
{
  return x % 2 == 0;
}
```

If you want a function pointer that doesn't return a value, you can use the `void` type.
```
fn A()
{
  f fn!<i32, i32, void> = Print;
  f(1, 2);
}

fn Print(x i32, y i32)
{
  // Do printing here
}
```

Function pointers follow the same mutability rules as all other types.

Function pointers can be reassigned, passed to/from functions, stored in structs, etc.

## Context
Every function in Raptor contains a secret parameter named `context`. This is implicitly passed through into every call, including via [function pointers](#function-pointers) and [operator overloads](#operator-overloading). Its type is Context*, where Context is a struct containing:
* `applicationName` - `string` - Automatically set based on the `name` in the [meta-program](#meta-program).
* `applicationVersion` - `ApplicationVersion` - Automatically set based on the `version` in the [meta-program](#meta-program).
* `panicHandler` - `PanicHandler` - See more under [panic](#panic).
* `globalAllocator` - `Allocator` - See more under [allocators](#allocators).
* `tempAllocator` - `Allocator` - See more under [allocators](#allocators).
* `consoleHandler` - `ConsoleHandler` - Handles reading/writing to the console, with the standard library exposing methods for using these. To work properly with Raptor.IO, writing should not produce a new line unless the new line character is passed in the input string. Utility functions in Raptor.IO.
* `logHandler` - `LogHandler` - Handles logging, including a log level. As it is the more generic option, this should be the default for standard logging - switching to `consoleHandler` only when you explicity intend to iteract with the console. Utility functions in Raptor.IO.
* `fileHandler` - `FileHandler` - Handles interacting with the file system. Utility functions in Raptor.IO.

The context is designed to allow easy configurability of certain core logic, such as how memory allocations are done.

You can use the context just like any other struct.
```
fn Main()
{
  applicationName string = context.applicationName;
}
```

You can override the context with the `using` keyword. The provided context will be used within this scope of that block, and passed through to any functions called within it.
```
fn Main()
{
  // Set the context within the block to the new instance returned by NewContext
  using NewContext("NewApplicationName", 1)
  {
    // This will use the new
    PrintContext();
  }

  // This will use the original context again
  PrintContext();
}

fn NewContext(applicationName string, majorVersion i32) Context
{
  // Create a new Context object and return it - this does not override the context variable.
  // The spread (..*context) copies every field that isn't set explicitly from the current context.
  return Context
  {
    applicationName: applicationName,
    applicationVersion:
      ApplicationVersion
      {
        major: majorVersion,
        minor: majorVersion + 1,
        patch: majorVersion + 2,
        description: applicationName
      },
    ..*context
  };
}

fn PrintContext()
{
  printf(CStr(context.applicationName), 0);
  printf(CStr(" "), 0);

  printf(CStr("%d."), context.applicationVersion.major);
  printf(CStr("%d."), context.applicationVersion.minor);
  printf(CStr("%d-"), context.applicationVersion.patch);
  printf(CStr(context.applicationVersion.description), 0);
  printf(CStr("\n"), 0);
}
```

## Panic
The preferred way to handle error scenarios in Raptor is to use [Result](#inbuilt-types) and [Maybe](#inbuilt-types), but sometimes things just go so wrong that it's not safe to even do that (or it's too much effort). The `panic` keyword lets you immediately terminate the program in error scenarios.

```
fn Divide(x i32, y i32) i32
{
  if (y == 0)
  {
    panic "Divide by zero.";
  }

  return x / y;
}
```

When a panic is triggered, the code will first run a panic handler which is stored in the [context](#context). This isn't designed to suppress the error (like try/catch), but rather to give an opportunity to do any last work before terminating (e.g. writing the error to a file). Panic handlers can have state.
```
module Main;

extern printf(str i8*);

fn Main()
{
	panicState PanicState mut = PanicState { prefaceMessage: "Preface message: " };
	using Context { panicHandler: GetPanicHandler(&panicState), ..*context }
	{
		panic "PanicWithState";
	}
}

fn GetPanicHandler(panicState PanicState mut*) PanicHandler
{
	return PanicHandler!<PanicState>(panicState, PrintPanic, PanicStrategy::Exit);
}

fn PrintPanic(state PanicState mut*, ex Exception*)
{
	printf(CStr(state.prefaceMessage));
	printf(CStr(ex.message));
}

struct PanicState
{
	prefaceMessage string;
}
```

A panic handler has the following fields:
* A pointer to the state
* A function pointer which takes in your state pointer and an Exception*
* A PanicStrategy, which says whether to abort badly or exit gracefully (the default is to abort badly)

This system is to designed to allow, but not encourage, using setjmp/longjmp to suppress crashes.

## Allocators
Raptor utilises a complex, powerful, and flexible memory management technique known as "Getting The Programmer To Do It Themselves". To support this, the language has first class support for custom allocators.

Allocators allow you to request a block of memory at runtime of any size, where the size doesn't have to be known at compile time. This can be useful for large allocations or items of unknown size at compile time.

The [context](#context) has a `globalAllocator` which can be overridden. The default `globalAllocator` uses `malloc` and `free`.

The [context](#context) has a `tempAllocator` which can be overridden. The default `tempAllocator` is an arena allocator with 1MB arenas, and will add more arenas as needed. Large allocations are supported and will also be freed with `FreeAll`.

### Key Allocator Functions
* `Alloc(size i32, allocator Allocator = context.globalAllocator) i8 mut*` - allocate an unitialised block of memory of the given size, using the given allocator
* `Alloc!<T>(allocator Allocator = context.globalAllocator) T mut*` - allocate an unitialised block of memory large enough for the type `T`, using the given allocator
* `AllocArr!<T>(count i32, allocator Allocator = context.globalAllocator) T mut[]` - allocates an unitialised block of memory large enough for an array of type `T` and length `count`, using the given allocator, returning a slice
* `Free!<T>(toFree T*, allocator Allocator = context.globalAllocator)` - frees the given pointer, using the given allocator
* `FreeArr!<T>(toFree T[], allocator Allocator = context.globalAllocator)` - frees the given slice, using the given allocator
* `FreeAll(allocator Allocator = context.globalAllocator)` - useful for things like arena allocators but not supported on all allocators, this will free all the memory allocated by the given allocator
* `Make!<T>(val T, allocator Allocator = context.globalAllocator) T mut*` - allocate a block of memory large enough for the type `T` and initialise it to the given value, using the given allocator
* `MakeArr!<T>(val T[], allocator Allocator = context.globalAllocator) T mut[]` - allocates a block of memory large enough for an array of type `T` and length `count`, using the given allocator, returning a slice initialised to the provided values

### Custom Allocators
You can create your own custom allocators using `fn Allocator!<T>(state T mut*, func fn!<AllocatorAction, T mut*, i32, i8*, i8* mut>) Allocator`. The given function pointer handles needs to handle allocating, freeing, and (if supported) freeing all.

Custom allocators are unconcerned with types or initialising values - all they are responsible for is allocating/freeing a block of memory of a given size.

An example of a simple custom allocator can be seen below.
```
module Main;

extern printf(str i8*, param i32);
extern malloc(size i32) i8 mut*;
extern free(ptr i8*);

struct State
{
  allocCount i32;
  freeCount i32;
  freeAllCount i32;
}

fn CustomAlloc(action AllocatorAction, state State mut*, numberOfBytes i32, toFree i8*) i8 mut*
{
  switch(action)
  {
    case .Alloc:
      // Increment the number of allocations and then return a block of memory using malloc
      state.allocCount++;
      return malloc(numberOfBytes);

    case .Free:
      // Increment the number of frees
      state.freeCount++;

      // Free the memory
      free(toFree);

      // Have to return a pointer, so just return an invalid fake one which will never be used
      fake i8 mut = 0 as i8;
      return &fake;

    case .FreeAll:
      // Increment the number of FreeAll calls
      state.freeAllCount++;

      // Have to return a pointer, so just return an invalid fake one which will never be used
      fake i8 mut = 0 as i8;
      return &fake;
  }
}

fn Main()
{
  s State mut = State { allocCount: 0, freeCount: 0, freeAllCount: 0 };
  allocator Allocator mut = Allocator!<State>(&s, CustomAlloc);

  ptr i32 mut* = Alloc!<i32>(allocator);
  *ptr = 42;

  printf(CStr("%d\n"), *ptr);

  Free!<i32>(ptr, allocator);

  printf(CStr("alloc count: %d\n"), s.allocCount);
  printf(CStr("free count: %d\n"), s.freeCount);
  printf(CStr("freeAll count: %d\n"), s.freeAllCount);
}
```

## Defer
Having to free your memory, potentially long after you allocate it, can be annoying, buggy, and hard to read. The `defer` keyword solves this problem by allowing you to tell the compiler to perform an action at the end of the scope.

```
fn Example()
{
  ptr i32 mut* = Alloc!<i32>();
  defer Free!<i32>(ptr);

  // Lots of other stuff here

  // Defer runs here, at the end of the scope
}
```

Deferred statements will always run at the end of the block it's defined in, including if you `break`/`continue`/`return` out of that scope.

Defers run in reverse order to how they're defined.

While `defer` is primarily intended for clearing up memory, you can defer any expression. An example of when this may be useful would be for a stopwatch, such as:
```
fn Example()
{
  startTime var = GetStartTime();
  defer PrintTimeTaken(startTime);

  // Code here

  if(something)
  {
    // The defer runs here
    return;
  }

  // More code here
  // The defer runs here as well
}
```

## Arrays
Arrays are contiguous blocks of memory that are allocated in place (e.g. the stack). All items in an array are of the same type, and the length of the array must be a positive integer known at compile time.

Arrays are denoted by adding the `[length]` to the end of the type. They can be directly initialised by putting a comma-separated list of values between two square brackets.
```
// Create an array of 5 i32s, initialised with the values 1-5
x i32[5] = [1, 2, 3, 4, 5];
```

You can initialise all values in an array to the same value using `[arrLength; initValue]`.
```
// Create an array of 5 i32s, with all slots initialised to 0
x i32[5] = [5; 0];
```

You can index an array with the index operator. Arrays are zero indexed. Indexing with a value less than zero or greater than or equal to the length of the array will cause the application to [panic](#panic).
```
x i32[5] = [1, 2, 3, 4, 5];
for(i in 0..5)
{
  printf(CStr("%d\n"), x[i]);
}

// These would panic at runtime
x[-1];
x[5];
```

You can not [mutate](#mutability) the values inside an array unless the array is marked as `mut`.
```
// Not allowed because x is immutable
x i32[3] = [1, 2, 3];
x[0] = 4;

// Allowed because y is mutable
y i32[3] mut = [1, 2, 3];
y[0] = 4;
```

You can get the length of an array by using the inbuilt `len` function, which takes in array pointers of any type.
```
arr i32[3] = [1, 2, 3];
length i32 = len(&arr); // length would equal 3 for this example
```

## Slices
Sometimes you don't know the size of an array at compile time, or you want your code to be generic in supporting any length of array. Slices solve this problem via indirection: the data is not stored directly into a slice, but rather in a pointer to an array. That can be thought of as fat pointers with an associated length.

Slices are denoted by putting `[]` after a type - e.g. `i32[]`.

You can take a slice to an array like below:
```
x i32[5] = [1, 2, 3, 4, 5];

// The slice includes all elements of the array
slice1 i32[] = x[:];

// The slice includes the second and third elements of the array (since arrays are zero indexed) - start is inclusive but end is exclusive
slice2 i32[] = x[1:3];

// The slice includes all elements, starting at the 3rd element (since the start is inclusive)
slice3 i32[] = x[2:];

// The slice includes the first 3 elements (since arrays are zero indexed and the end is exclusive)
slice4 i32[] = x[:3];
```

There are also [allocator](#allocators) functions designed for allocating/initialising slices directly, which can be useful when declaring large slices or where the length is unknown at compile time.

Slices are bound checked, and the same indexing rules/logic apply as with [arrays](#arrays).

Slices follow the same [mutability rules](#mutability) as [pointers](#pointers). You cannot make a mutable slice from an immutable array.
```
// This is allowed
arr i32[3] mut = [10, 20, 30];
slice1 i32 mut[] = arr[:];
slice1[0] = 0;

// This is not allowed, as slice2 is immutable
slice2 i32[] = arr[:];
slice2[0] = 0;
```

It is possible to create a slice directly from a pointer, using `SliceFromPointer(ptr T*, length i32)`. This is an [unsafe](#unsafe) function designed from niche scenarios and interoperability with C code.

## Lists
A `List` is an inbuilt resizable array, which will automatically move and resize as data is added. Since it is such a common and useful type, it has a shortcut built into the language where you can suffix a type with `[+]` to make it a `List`.

Lists are bounds checked in the exact same way as arrays/slices.

```
  list i32[+] mut = List!<i32>();

  Add!<i32>(&list, 1);
  Add!<i32>(&list, 2);
  Add!<i32>(&list, 3);
  
  printf(CStr("%d\n"), list.count);

  // Instead of len, lists have an immutably public count field  
  for (i in 0..list.count)
  {
  	printf(CStr("%d\n"), list[i]);
  }
```

`i32[+]` and `List!<i32>` are semantically identical, and will be expanded to the exact same code by the compiler.

Creating a `List!<T>` with `List!<T>()` is guaranteed to allocate no additional memory. Memory is only allocated when an item is added. You can optionally provide a custom [allocator](#allocators) to the function, which will be used for all allocations of that `List`.

## Casts
There are no implicit casts in Raptor. Instead, the `as` operator can be used to cast a type to another type.
```
x i32 = 5;
y i16 = x as i16;
```

The (current) rules of casting are:
* Integer types can be cast to any other integer type
* Floating point types can be cast to any other floating point type
* Enum type can be cast `i32`
* Pointers types can be cast to other pointer types, but this is [unsafe](#unsafe)
* All other casts are prohibited

## Operator Overloading
It can sometimes be useful for [structs](#structs) to be able to define behaviour for operators within the language, especially with mathematical types. Operator overloads can be added to a struct body to define how that struct behaves with different operators.

```
struct Vec2
{
	x i32;
	y i32;

	fn operator+(v Vec2*, i i32*) Vec2
	{
		return Vec2 { x: v.x + *i, y: v.y + *i };
	}
}
```

The following operators are overloadable:
* \+
* \-
* \*
* /
* ==
* []

Operator overloads can not be generic and not have varargs.

For all operator overloads:
* The first argument must match the containing struct type
* The first argument must be a single level pointer
* The return type cannot be `void`

### Mathematical (+, -, *, /)
Mathematical operators take in exactly two fully immutable parameters. They cannot return pointers, but can return any non-pointer type.

Compound assignment will use the corresponding non-compound operator, which will then automatically store into the variable.

```
module Main;

extern printf(str i8*, x i32, y i32);

fn Main()
{
  v Vec2 mut = Vec2 { x: 5, y: 6 };
  delta Vec2 = Vec2 { x: 1, y: 2 };

  v += delta;
  printf(CStr("%d,%d\n"), v.x, v.y);

  v2 Vec2 = v - 2;
  printf(CStr("%d,%d\n"), v2.x, v2.y);
}

struct Vec2
{
  x i32;
  y i32;

  fn operator+(lhs Vec2*, rhs Vec2*) Vec2
  {
    return Vec2 { x: lhs.x + rhs.x, y: lhs.y + rhs.y };
  }

  fn operator-(lhs Vec2*, rhs i32*) Vec2
  {
    return Vec2 { x: lhs.x - *rhs, y: lhs.y - *rhs };
  }
}
```

### Comparison
Comparison takes in exactly two fully immutable parameters of the same type, and must return `bool`.

The overload is only defined for the `==` operator - the `!=` operator is automatically defined as the inverse of the result from `==`.

```
module Main;

extern printf(str i8*);

fn Main()
{
  a Vec2 = Vec2 { x: 5, y: 6 };
  b Vec2 = Vec2 { x: 5, y: 7 };

  if (a == b)
  {
    printf(CStr("Equal\n"));
  }
  else if (a != b)
  {
    printf(CStr("Not Equal\n"));
  }
}

struct Vec2
{
  x i32;
  y i32;

  fn operator==(lhs Vec2*, rhs Vec2*) bool
  {
    return lhs.x == rhs.x and lhs.y == rhs.y;
  }
}
```

### Index
Indexing takes in exactly three parameters. The first parameter may be a mutable pointer, but none of the other arguments can be. Unlike other operator overloads, indexing must return a pointer (but still can't return void).

The `forStore` parameter is determined by whether the calling expression is planning to store into the result. An example of where this can be useful is in HashMaps.

```
module Main;

extern printf(str i8*, param i32);

fn Main()
{
  v Vec2 mut = Vec2 { x: 5, y: 10 };
  v[0] = 6;
  printf(CStr("%d\n"), v[0]);

  v2 Vec2 = Vec2 { x: 1, y: 2 };
  printf(CStr("%d\n"), v2[1]);
}

struct Vec2
{
  x i32;
  y i32;

  fn operator[](this Vec2*, i i32*, forStore bool) i32*
  {
    if (*i == 0)
    {
      return &(this.x);
    }

    return &(this.y);
  }

  fn operator[](this Vec2 mut*, i i32*, forStore bool) i32 mut*
  {
    if (*i == 0)
    {
      return &(this.x);
    }

    return &(this.y);
  }
}
```

## Unsafe
Raptor has been carefully designed to balance safety, freedom, convenience, and speed. However, sometimes the rules of the language can be too restrictive. The `unsafe` keyword lets you loosen the rules, in specific and clearly marked pieces of code, without giving up everything. The `unsafe` system is there to give the programmer the opportunity to say "I know what I'm doing and I'm happy to take on more responsibility here".

To clearly label the unsafe behaviour being employed, and to give granularity in what safety you're giving up, you have to specifically say what piece of unsafe functionality you want. You can specify multiple bits of unsafe functionality by separating them with a comma.

```
unsafe(CallUnsafe, StructInternals)
{
  // Do stuff
}
```

### CallUnsafe
Certain functions can be marked as `unsafe`, and these can only be called from inside `CallUnsafe`.

```
fn unsafe MyUnsafeFunction()
{
  // Do stuff
}

fn Main()
{
  // This would be a compile error because MyUnsafeFunction is unsafe
  MyUnsafeFunction();

  unsafe(CallUnsafe)
  {
    // This is allowed because it's inside CallUnsafe
    MyUnsafeFunction();
  }
}
```

### PointerCast
Pointer [casts](#casts) are only allowed inside `PointerCast`.

```
fn Main()
{
  x i32 = 5;
  xPtr i32* = &x;
  
  // This would be a compile error as pointer casts usually aren't allowed
  badCast f32* = xPtr as f32*;

  unsafe(PointerCast)
  {
    // This is allowed because it's inside PointerCast
    goodCast f32* = xPtr as f32*;
  }
}
```

### StructInternals
`StructInternals` lets you bypass any struct [access modifier](#access) restrictions from different modules.
```
// File 1
module A;

pub struct Example
{
  get x i32;
  y i32;
}

// File 2
module B;
fn Example()
{
  unsafe(StructInternals)
  {
    // This wouldn't normally be allowed as y is private
    example Example mut = Example { x: 1, y: 2 };

    // This wouldn't normally be allowed as x is marked with get
    example.x++;

    // This wouldn't normally be allowed as y is private
    y i32 = example.y;
    example.y++;
  }
}
```

### Default
`default!<T>()` is a special function that returns an instance of `T` where all fields have their default zero values.

```
struct Test
{
  val1 i32;
  val2 bool*;
}

fn Main()
{
  // This wouldn't be allowed as it's outside Default
  t1 Test = default!<Test>();

  unsafe(Default)
  {
    // val1 = 0, val2 = null
    t2 Test = default!<Test>();
  }
}
```

## Libraries
You can make your project a library but changing the OutputType in your [meta-program](#meta-program). To include a library, you can add an `IncludedLibrary` to your meta-program.

When compiled, libraries produce both a `.lib` (`.a` on Linux) and `.raptormanifest`. Both of these are required for the library to be used in other libraries/applications.

`Main` cannot exist in a library.

Items inside libraries are hidden from other packages by default. To make a [struct](#structs), [enum](#enums), [function](#functions), or [constraint](#constraints) visible to other package, it has to be marked with the `export` modifier - this otherwise has the same properties as `pub`.

```
export struct TestStruct
{ }
```

Types used as parameters, return types, constraints, or fields in exported items must also be marked as exported.

The manifest contains information about what versions of different libraries are compatible. There must exist a valid, semantic version resolution for each library and its dependencies.

## Bitwise Operators
Since bitwise operators are not expected to be frequently used, they do not have a dedicated operator within the language. Instead they are used via intrinsic functions.

* `bitAnd(lhs, rhs)` - bitwise and
* `bitOr(lhs, rhs)` - bitwise or
* `bitXor(lhs, rhs)` - bitwise xor
* `bitNot(val)` - bitwise not
* `bitShiftLeft(val, numberOfBitsToShift)` - bit shift left
* `bitShiftRight(val, numberOfBitsToShift)` - bit shift right

Bitwise operators have to be integers and, where there are multiple parameters, the parameters must be of the same type.

## Inbuilt Types
Inbuilt types are available in all modules by default.

### Maybe
The `Maybe!<T>` type is used to represent when a value may or may not be present. It is an [enum](#tagged-unions) with two possible states:
* `None`
* `Some { val T }`

### Result
The `Result!<T, E>` type is used to when a process can return either a result or an error. It is an [enum](#tagged-unions) with two possible states:
* `Ok { val T }`
* `Error { err E }`

## Meta Statements
Meta statements allow you to do simple logic at compile time. They are prefixed with `#`.

### Code Location
The following meta statements can be used to get compile time information about code location:
* `#line` - Current line number as an i32
* `#filename` - Current file name as a string
* `#filepath` - Current file path as a string
* `#function` - Current function name

### Logging
The following meta statements can be used to log information to the compiler:
* `#log` - Prints a string to the compile output
* `#info` - Add a non-fatal information log to the build logs
* `#warn` - Add a non-fatal warning log to the build logs
* `#error` - Add a fatal error log to the build logs

### Platform
* `#os` - Returns an `OperatingSystem` enum representing the currently running system's operating system.

### Compile Time If/Else

`#if` and `#else` function the same as normal [if statements](#if), with a few caveats:
* The conditional value must be computable at compile time
* Branching is done before the code is analysed
* It does not create a new scope

```
module Main;

extern printf(str i8*, ...);

fn Main()
{
  #if (!true)
  {
    // This code isn't analysed or output to the generated binary
    str string = "Hello\n";
  }
  #else
  {
    // This is available after the #else block as no new scope is created
    str string = "World\n";
  }

  printf(CStr(str));
}
```

## Meta Program
Most languages have some form of project management file which controls the configuration of how your application builds, or they leave this up to the IDE or compiler implementation. Examples of this would be: `.csproj`, `cargo.toml`, `package.json`, etc. These are clear and tend to work well, but can be limiting and don't allow you to do more dynamic logic as part of your build system - often forcing people to resort to `.bat` scripts before/after builds.

Raptor uses a different system where, instead of a static file, you have a custom program that runs at compile time - this is the meta program. This is stored in a separate file alongside the rest of your code. It is compiled first and then run at compile time before/during/after the compilation of your main project.

Meta programs have the full power of the language, and mean you don't need to change between random scripting languages for your build system. You can do whatever you like in your meta program, such as: interacting with the file system, network calls, or running Doom.

When you compile your project from the command line, the `/meta` flag is used to signal that it's a meta program.

### Project Setup
The most basic meta program simply configures your project.

There are 4 main entry points to a meta program. These must all be present and should be defined in the module `Main` - separate to your main codebase.

* `fn GetProject() Project*` - runs before everything else, takes no arguments, and returns a **heap alllocated** Project pointer
* `fn OnSuccess(buildLogs BuildLog[])` - runs only once the project has been fully compiled successfully, taking in the build logs from the compilation
* `fn OnFailure(buildLogs BuildLog[])` - runs when issues are found during compilation, taking in all the build logs from the compilation
* `fn Analyse(buildLogs BuildLog[+] mut*, flags CompileFlags*, ast TypedAst*)` - [see below](#analysis)


```
module Main;

using Meta;

fn GetProject(flags CompileFlags*) Project*
{
    files var mut = List!<string>();
    libs var mut = List!<IncludedLibrary>();

    // Add your files (this could be done programmatically)
    Add!<string>(&files, "Main.raptor");
    
    // Add the standard library
    Add!<IncludedLibrary>(
      &libs,
      IncludedLibrary { name: "Raptor", minimumVersion: MinProjectVersion(), maximumVersion: MaxProjectVersion(), source: LibrarySource::Raptor });
    
    additionalCompileFlags var mut = List!<AdditionalCompileFlag>();

    // Heap allocate the Project and return it to the compiler
    return Make!<Project>(Project
    {
        name: "test",
        version: ProjectVersion { major: 0, minor: 0, patch: 1, description: "prerelease" },
        outputType: OutputType::Exe,
        debugSymbols: true,
        optimisationLevel: OptimisationLevel::None,
        externUnsafe: false,
        files: files,
        libraries: libs,
        isMetaProgram: false,
        additionalCompileFlags: additionalCompileFlags,
        emitIiToFile: false
    });
}

fn Analyse(buildLogs BuildLog[+] mut*, flags CompileFlags*, ast TypedAst*)
{
  // Can run arbitrary analysis code, which can add custom build logs for the compiler to detect
}

fn OnSuccess(buildLogs BuildLog[], flags CompileFlags*)
{
  // Could go on to publish the artifact, upload the logs to a server, etc
}

fn OnFailure(buildLogs BuildLog[], flags CompileFlags*)
{
  // Could publish the errors to a server, run an LLM to automatically try to solve the errors, etc
}
```

`optimisationLevel` maps onto LLVM's `-O0` to `-O3` (`None`, `Less`, `Default`, `Full`). Anything above `None` runs LLVM's standard optimisation pipeline over the IR, uses the matching backend code generation level, and sets the linker's dead-code elimination (`/OPT:REF`) and identical-code folding (`/OPT:ICF`) options (`Less` enables only `/OPT:REF`).

### Analysis
While Raptor is built around trying to provide a good baseline for design, ultimately the person writing a program knows their domain the best, and should be able to easily enforce custom rules to fit the language closer to that domain.

The `Analyse` meta function allows your meta program to do a final pass over the compiling code and do analysis. The full AST is available and, since it runs after all the standard analysis the compiler does, everything is fully type-checked. Unlike some other functions in the meta program, the build logs are fully mutable and the compiler will treat them just like any other build log.

While the `Analyse` step is primarily designed for analysis (and is therefore excellently named), it also acts as a good opportunity to do any other custom work you want while the type-checked AST is available. For example, you could generate documentation or a C API for your code from the AST.

A very basic `Analyse` function that just prints all the function names to the console at compile time could be:
```
fn Analyse(buildLogs BuildLog[+] mut*, flags CompileFlags*, ast TypedAst*)
{
    files TypedFileAst*[] = ast.files;
    printf(CStr("%d files\n"), len(&files));

    // Loop through each of the files
    for(i in 0..len(&files))
    {
        file TypedFileAst* = files[i];
        body TypedExpression*[] = file.ast;

        // Loop through the top level items of the file
        for(j in 0..len(&body))
        {
            expr TypedExpression* = body[j];

            // If it's a function then handle it, otherwise just skip and move on
            switch(*expr.expr)
            {
                case .Function(e):
                    // Print the function name to the compiler console
                    printf(CStr("Function (%s)\n"), CStr(e.function.name));
                default: {}
            }
        }
    }
}
```

### AST Manipulation
Not implemented yet

### Token Level Manipulation
Not implemented yet

## Compile Flags
Compile flags are custom key/value pairs which can be passed into the meta program and set by the a meta program. Compile flags are set by the meta program via the `additionalCompileFlags` parameter in `Project` object.

Meta programs can access the compile flags via the `CompileFlags*` parameter passed into each of the meta program entry points. The following functions currently exist for interacting with this:
* `fn GetCompileFlag(flags CompileFlags*, flag string) Maybe!<string>`
* `fn GetAllCompileFlagNames(flags CompileFlags*) string[]`

For your main code, you can access the compile flags at compile time using the `#compileFlag` keyword. This takes in the name of the flag and a default value for if the flag is not found. The type of the compile flag is determined based on the type of the default parameter, and it is a compile error for these types to not match up. The list of valid types for `#compileFlag` are:
* `i32`
* `bool`
* `string`

```
// a1 will equal 5; a2 will equal 42
// Meta program: Add!<AdditionalCompileFlag>(&additionalCompileFlags, AdditionalCompileFlag { name: "MyCustomFlag", value: "5" });
a1 i32 = #compileFlag("MyCustomFlag", 42);
a2 i32 = #compileFlag("NotARealFlag", 42);

// b1 will equal true, b2 will equal false
// Meta program: Add!<AdditionalCompileFlag>(&additionalCompileFlags, AdditionalCompileFlag { name: "MyCustomFlag", value: "true" });
b1 bool = #compileFlag("MyCustomFlag", false);
b2 bool = #compileFlag("NotARealFlag", false);

// c1 will equal "Hello", b2 will equal "Missing"
// Meta program: Add!<AdditionalCompileFlag>(&additionalCompileFlags, AdditionalCompileFlag { name: "MyCustomFlag", value: "Hello" });
c1 string = #compileFlag("MyCustomFlag", "Missing");
c2 string = #compileFlag("NotARealFlag", "Missing");

// Meta program: Add!<AdditionalCompileFlag>(&additionalCompileFlags, AdditionalCompileFlag { name: "MyCustomFlag", value: "Hello" });
// This will be a compile error because "Hello" cannot be parsed to a bool
d1 bool = #compileFlag("MyCustomFlag", false);

// Meta program: Add!<AdditionalCompileFlag>(&additionalCompileFlags, AdditionalCompileFlag { name: "MyCustomFlag", value: "Hello" });
// This will be a compile error because "Hello" cannot be parsed to an i32
e1 i32 = #compileFlag("MyCustomFlag", 0);
```

The compiler also provides the following built-in flags, which can be used with `#if` to write platform specific code. Flags passed to the compiler or set by a meta program take precedence over these.
* `raptor.windows` - `true` when compiling on Windows
* `raptor.linux` - `true` when compiling on Linux

```
#if (#compileFlag("raptor.windows", false))
{
  // Windows only code
}
#else
{
  // Code for other platforms
}
```

## Reflection
Reflection allows you to do analysis of types at both compile time and runtime.

`typeof!<T>()` returns a `Type*`. `Type` contains the following fields:
* `id` - `i64` - the unique identifier associated with this type
* `name` - `string` - the name of the type
* `moduleName` - `string` - the name of the module that contains the type
* `fullName` - `string` - the combination of the `moduleName` and `name`
* `accessModifier` - `AccessModifier` - private/get/pub
* `kind` - `TypeKind` - see below (runtime only)
* `size` - `i32` - the ABI size of the type (runtime only)
* `isExported` - `bool` - whether the type is exported

`TypeKind` is an [enum](#tagged-unions) of all the different sorts of type in Raptor. Possible values are:
* Void
* I8
* I16
* I32
* I64
* F32
* F64
* Function { returnType Type*, args Type*[], isVarArgs bool }
* Pointer { derefType Type*, derefMut bool }
* Struct { fields StructField[] }
* Enum { variants EnumVariant[] }
* Array { elementType Type*,  length i32, elementTypeMut bool }
* Slice { elementType Type*, elementTypeMut bool }

```
fn PrintType(type Type*)
{
	printf(CStr(type.name));
	printf(CStr("\n"));

	printf(CStr(type.moduleName));
	printf(CStr("\n"));

	printf(CStr(type.fullName));
	printf(CStr("\n"));

	printf(CStr("%d\n"), type.accessModifier as i32);
	printf(CStr("%d\n"), type.kind as i32);
	printf(CStr("%d\n"), type.size);

	PrintBool(type.isExported);

	switch (type.kind)
	{
		case .Pointer(derefType, derefMut):
			PrintType(derefType);
			PrintBool(derefMut);

		case .Struct(fields):
			printf(CStr("%d\n"), len(&fields));
			for (i in 0..len(&fields))
			{
				printf(CStr(fields[i].name));
				printf(CStr("\n"));
				PrintType(fields[i].type);
				printf(CStr("%d\n"), fields[i].access as i32);
			}

		case .Enum(variants):
			printf(CStr("%d\n"), len(&variants));
			for (i in 0..len(&variants))
			{
				printf(CStr(variants[i].name));
				printf(CStr("\n"));
				printf(CStr("%d\n"), variants[i].value);
				printf(CStr("%d\n"), len(&(variants[i].fields)));
				for (j in 0..len(&(variants[i].fields)))
				{
					printf(CStr(variants[i].fields[j].name));
					printf(CStr("\n"));
					PrintType(variants[i].fields[j].type);
					printf(CStr("%d\n"), variants[i].fields[j].access as i32);
				}
			}

		case .Array(elementType, count, elementMut):
			PrintType(elementType);
			printf(CStr("%d\n"), count);
			PrintBool(elementMut);

		case .Slice(elementType, elementMut):
			PrintType(elementType);
			PrintBool(elementMut);

		case .Function(returnType, args, isVarArgs):
			PrintType(returnType);
			printf(CStr("%d\n"), len(&args));
			for (i in 0..len(&args))
			{
				argType Type* = args[i];
				PrintType(argType);
			}
			PrintBool(isVarArgs);

		default: {}
	}
}

fn PrintBool(b bool)
{
	if (b)
	{
		printf(CStr("true\n"));
	}
	else
	{
		printf(CStr("false\n"));
	}
}

```
