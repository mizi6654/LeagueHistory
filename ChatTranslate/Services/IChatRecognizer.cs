namespace League.ChatTranslate.Services
{
    public interface IChatRecognizer
    {
        string Name { get; }
        Task<string> RecognizeAsync(byte[] imageBytes, IProgress<string>? progress = null, CancellationToken ct = default);
    }
}