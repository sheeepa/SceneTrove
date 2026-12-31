namespace SceneTrove.Contracts;

// Compatibility wiring only. Desktop commands keep separate typed owners as the old monolithic client retires.
public sealed record WorkspacePorts(ILibrary Sources, IPacks Packs, ILibraryStorage Storage, ISelection Selection,
    ISmart Smart, IReferences Pictures, IIndexControl Index, IPositions Positions, IExtensions? Presets = null);
