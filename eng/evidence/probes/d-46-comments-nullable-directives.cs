#nullable enable
/// <summary>Doc comment.</summary>
#pragma warning disable CS0219
int unused = 1; // trailing
#pragma warning restore CS0219
/* a /* not nested */ WriteLine("a // not a comment"); // "not a string
WriteLine(@"/* text */");
WriteLine("""// text""");
#line 100 "other.cs"
WriteLine(2);
#line default
