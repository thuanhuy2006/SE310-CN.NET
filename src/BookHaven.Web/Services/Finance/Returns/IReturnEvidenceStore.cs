namespace BookHaven.Web.Services.Finance.Returns;

public class ReturnEvidenceOptions
{
    public const string Section = "ReturnEvidence";

    /// <summary>Thư mục lưu ảnh bằng chứng (ngoài wwwroot). Nếu rỗng dùng App_Data/return-evidence.</summary>
    public string? StorageRoot { get; set; }

    /// <summary>Dung lượng tối đa mỗi tệp ảnh (mặc định 5 MB).</summary>
    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Số ảnh tối đa mỗi yêu cầu đổi trả.</summary>
    public int MaxFilesPerRequest { get; set; } = 5;
}

public record EvidenceUpload(string FileName, string ContentType, long Length, Func<Stream> OpenReadStream);

public interface IReturnEvidenceStore
{
    Task<IReadOnlyList<string>> SaveManyAsync(IReadOnlyList<EvidenceUpload> files, CancellationToken ct = default);
    (Stream Stream, string ContentType)? OpenRead(string storageKey);
    void DeleteMany(IEnumerable<string> storageKeys);
}
