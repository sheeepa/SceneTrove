namespace SceneTrove.Modules.Metadata.Contracts;

// Previous paths resolve old decisions without rewriting personal rows, shared tags or exclusions.
public sealed record VocabularyTerm(string Path,bool Category,string? Color,string[] Aliases,string[] Previous);
public sealed record VocabularyBook(long Version,string Library,VocabularyTerm[] Current,VocabularyTerm[]? Undo,
    string LastOperation)
{
    public static VocabularyBook Empty=>new(0,"",[],null,"");
}
