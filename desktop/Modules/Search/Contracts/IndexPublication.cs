namespace SceneTrove.Modules.Search.Contracts;

public sealed record SealedIndex(VectorGeneration Generation,string Seal);
public sealed record IndexPointer(string Epoch,SealedIndex? Active,SealedIndex? Previous)
{
    public static readonly IndexPointer Empty=new("empty",null,null);
}

// Only the library owner can make a sealed generation readable. The vector store
// holds payloads and a resumable draft. A secondary library receives a snapshot.
public interface IIndexPublication
{
    IndexPointer Read();
    VectorScope CurrentScope {get;}
    void Switch(IndexPointer expected,SealedIndex next,CancellationToken ct);
}
