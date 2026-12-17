namespace LocalGPT.BusinessObjects;

public sealed record WeightFileInfo(string Name, long Bytes, string Sha256);
public sealed record WeightFileTransfer(string Repository, string FileName, string Revision, string Sha256);
public sealed record WeightLibrary(string Folder, string[] Files);
