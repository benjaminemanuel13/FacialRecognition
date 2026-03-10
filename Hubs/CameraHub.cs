using FacialRecognition.Models;
using FacialRecognition.Services;
using Microsoft.AspNetCore.SignalR;

namespace FacialRecognition.Hubs;

public class CameraHub : Hub
{
    private readonly FaceDetectionService _detector;
    private readonly FaceRecognitionService _recogniser;
    private readonly PersonService _personService;
    private readonly ILogger<CameraHub> _logger;

    public CameraHub(
        FaceDetectionService detector,
        FaceRecognitionService recogniser,
        PersonService personService,
        ILogger<CameraHub> logger)
    {
        _detector = detector;
        _recogniser = recogniser;
        _personService = personService;
        _logger = logger;
    }

    /// <summary>
    /// Client sends a base64-encoded JPEG frame.
    /// Server detects faces, recognises each, and broadcasts results back to caller.
    /// </summary>
    public async Task SendFrame(string base64Jpeg)
    {
        byte[] jpegBytes;
        try
        {
            jpegBytes = Convert.FromBase64String(base64Jpeg);
        }
        catch
        {
            return; // Ignore malformed frames
        }

        var detections = _detector.DetectFaces(jpegBytes);
        var results = new List<FaceResult>();

        foreach (var (rect, grayRoi) in detections)
        {
            var (name, confidence) = _recogniser.Recognise(grayRoi);
            grayRoi.Dispose();

            if (name != "Unknown")
                _personService.OnPersonRecognised(name);

            results.Add(new FaceResult
            {
                X = rect.X,
                Y = rect.Y,
                W = rect.Width,
                H = rect.Height,
                Label = name,
                Confidence = Math.Round(confidence, 1)
            });
        }

        await Clients.Caller.SendAsync("ReceiveFaces", results);
    }

    /// <summary>
    /// Client sends a sample frame for enrolment — server detects the first face and returns
    /// a base64 thumbnail of the cropped face so the UI can preview it.
    /// Returns null if no face is detected.
    /// </summary>
    public async Task<string?> CaptureSample(string base64Jpeg)
    {
        byte[] jpegBytes;
        try { jpegBytes = Convert.FromBase64String(base64Jpeg); }
        catch { return null; }

        var detections = _detector.DetectFaces(jpegBytes);
        if (detections.Length == 0)
        {
            foreach (var (_, m) in detections) m.Dispose();
            return null;
        }

        var (rect, roi) = detections[0];
        string thumbBase64;
        try
        {
            thumbBase64 = Convert.ToBase64String(roi.ToBytes(".jpg"));
        }
        finally
        {
            foreach (var (_, m) in detections) m.Dispose();
        }

        await Clients.Caller.SendAsync("SampleCaptured", thumbBase64);
        return thumbBase64;
    }
}
