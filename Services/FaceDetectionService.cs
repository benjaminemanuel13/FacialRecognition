using OpenCvSharp;

namespace FacialRecognition.Services;

public class FaceDetectionService : IDisposable
{
    private readonly CascadeClassifier _cascade;
    private readonly ILogger<FaceDetectionService> _logger;
    private bool _disposed;

    public FaceDetectionService(ILogger<FaceDetectionService> logger, IWebHostEnvironment env)
    {
        _logger = logger;
        var cascadePath = Path.Combine(env.WebRootPath, "haarcascade_frontalface_default.xml");
        _cascade = new CascadeClassifier(cascadePath);
        _logger.LogInformation("FaceDetectionService initialised, cascade: {Path}", cascadePath);
    }

    /// <summary>
    /// Detects faces in a JPEG byte array.
    /// Returns tuples of (bounding rect, greyscale face ROI Mat) for each detected face.
    /// Caller is responsible for disposing the Mat objects.
    /// </summary>
    public (Rect Rect, Mat GrayRoi)[] DetectFaces(byte[] jpegData)
    {
        try
        {
            using var src = Cv2.ImDecode(jpegData, ImreadModes.Color);
            if (src.Empty()) return Array.Empty<(Rect, Mat)>();

            using var gray = new Mat();
            Cv2.CvtColor(src, gray, ColorConversionCodes.BGR2GRAY);
            
            using var grayEq = new Mat();
            Cv2.EqualizeHist(gray, grayEq);

            var rects = _cascade.DetectMultiScale(
                image: grayEq,
                scaleFactor: 1.1,
                minNeighbors: 5,
                flags: HaarDetectionTypes.ScaleImage,
                minSize: new Size(60, 60));

            var results = new List<(Rect, Mat)>();
            foreach (var rect in rects)
            {
                // Clamp ROI to image bounds
                var safeRect = new Rect(
                    Math.Max(0, rect.X),
                    Math.Max(0, rect.Y),
                    Math.Min(rect.Width, src.Width - rect.X),
                    Math.Min(rect.Height, src.Height - rect.Y));

                using var roi = new Mat(gray, safeRect);
                var resized = new Mat();
                Cv2.Resize(roi, resized, new Size(100, 100));
                Cv2.EqualizeHist(resized, resized); // Equalize ONLY the face
                results.Add((rect, resized));
            }
            return results.ToArray();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during face detection");
            return Array.Empty<(Rect, Mat)>();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _cascade.Dispose();
            _disposed = true;
        }
    }
}
