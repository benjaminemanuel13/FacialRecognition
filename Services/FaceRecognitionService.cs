using OpenCvSharp;
using OpenCvSharp.Face;
using FacialRecognition.Data;
using Microsoft.EntityFrameworkCore;


namespace FacialRecognition.Services;

public class FaceRecognitionService : IDisposable
{
    private readonly ILogger<FaceRecognitionService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly double _confidenceThreshold;
    private LBPHFaceRecognizer? _recognizer;
    private Dictionary<int, string> _labelMap = new();
    private readonly Lock _lock = new();
    private bool _isTrained;
    private bool _disposed;

    public FaceRecognitionService(
        ILogger<FaceRecognitionService> logger,
        IServiceScopeFactory scopeFactory,
        IConfiguration config)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _confidenceThreshold = config.GetValue<double>("FaceRecognition:ConfidenceThreshold", 80.0);
    }

    /// <summary>Load all stored samples and (re)train the LBPH model.</summary>
    public async Task TrainAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var persons = await db.Persons.Include(p => p.FaceSamples).ToListAsync();

        var images = new List<Mat>();
        var labels = new List<int>();
        var labelMap = new Dictionary<int, string>();

        foreach (var person in persons)
        {
            int validSamples = 0;
            foreach (var sample in person.FaceSamples)
            {
                if (sample.ImageData.Length == 0) continue;
                try
                {
                    var mat = NormaliseSample(sample.ImageData);
                    if (mat == null) continue;
                    images.Add(mat);
                    labels.Add(person.Id);
                    validSamples++;
                }
                catch { /* skip corrupted sample */ }
            }
            if (validSamples > 0)
                labelMap[person.Id] = person.Name;
        }

        lock (_lock)
        {
            _recognizer?.Dispose();
            _labelMap = labelMap;

            if (images.Count == 0)
            {
                _isTrained = false;
                _logger.LogInformation("No face samples — recognizer is untrained.");
            }
            else
            {
                _recognizer = LBPHFaceRecognizer.Create();
                _recognizer.Train(images, labels);
                _isTrained = true;
                _logger.LogInformation("LBPH trained on {Count} samples for {People} people.",
                    images.Count, labelMap.Count);
            }
        }

        foreach (var m in images) m.Dispose();
    }

    /// <summary>Attempt to recognise a greyscale face ROI Mat.</summary>
    public (string Name, double Confidence) Recognise(Mat grayRoi)
    {
        lock (_lock)
        {
            if (!_isTrained || _recognizer == null)
                return ("Unknown", 0);

            _recognizer.Predict(grayRoi, out int label, out double confidence);

            if (confidence > _confidenceThreshold || !_labelMap.ContainsKey(label))
                return ("Unknown", confidence);

            return (_labelMap[label], confidence);
        }
    }

    public bool IsTrained
    {
        get { lock (_lock) { return _isTrained; } }
    }

    /// <summary>
    /// Normalises a stored face-crop JPEG into the same 100×100 greyscale format
    /// that FaceDetectionService produces at recognition time.
    /// Stored samples are already face ROIs (cropped + equalised by the hub pipeline),
    /// so we just decode as greyscale and resize — no Haar re-detection needed.
    /// </summary>
    private static Mat? NormaliseSample(byte[] jpegData)
    {
        var gray = Cv2.ImDecode(jpegData, ImreadModes.Grayscale);
        if (gray.Empty()) { gray.Dispose(); return null; }
        
        // Samples stored via Enrol.razor -> CameraHub are ALREADY equalized 100x100 ROIs.
        if (gray.Width == 100 && gray.Height == 100)
            return gray;

        var resized = new Mat();
        Cv2.Resize(gray, resized, new Size(100, 100));
        gray.Dispose();
        return resized;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _recognizer?.Dispose();
            _disposed = true;
        }
    }
}
