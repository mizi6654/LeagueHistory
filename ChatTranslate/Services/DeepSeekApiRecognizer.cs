namespace League.ChatTranslate.Services
{
    public class DeepSeekApiRecognizer : IChatRecognizer
    {
        public string Name => "DeepSeek 官方 API";
        private readonly string _apiKey;

        public DeepSeekApiRecognizer(string apiKey) => _apiKey = apiKey ?? "";

        public Task<string> RecognizeAsync(byte[] imageBytes, IProgress<string>? progress = null, CancellationToken ct = default)
        => Task.FromResult("[DeepSeek官方API] 预留未实现");
    }
}