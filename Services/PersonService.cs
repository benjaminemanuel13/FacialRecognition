using FacialRecognition.Data;
using Microsoft.EntityFrameworkCore;
using OpenCvSharp;

namespace FacialRecognition.Services;

public class PersonService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly FaceRecognitionService _recognition;
    private readonly ILogger<PersonService> _logger;

    public PersonService(
        IServiceScopeFactory scopeFactory,
        FaceRecognitionService recognition,
        ILogger<PersonService> logger)
    {
        _scopeFactory = scopeFactory;
        _recognition = recognition;
        _logger = logger;
    }

    public async Task<List<Person>> GetAllPersonsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Persons
            .Include(p => p.FaceSamples)
            .OrderBy(p => p.Name)
            .ToListAsync();
    }

    /// <summary>
    /// Enrols a new person (or adds samples to existing) and retrains the model.
    /// Each sample is a JPEG byte array of a face crop.
    /// </summary>
    public async Task<Person> EnrolPersonAsync(string name, IEnumerable<byte[]> faceSamples)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var person = await db.Persons.FirstOrDefaultAsync(p => p.Name == name);
        if (person == null)
        {
            person = new Person { Name = name };
            db.Persons.Add(person);
            await db.SaveChangesAsync();
        }

        foreach (var sample in faceSamples)
        {
            db.FaceSamples.Add(new FaceSample
            {
                PersonId = person.Id,
                ImageData = sample
            });
        }
        await db.SaveChangesAsync();

        // Retrain on the updated dataset
        await _recognition.TrainAsync();
        _logger.LogInformation("Enrolled '{Name}' with {Count} new samples.",
            name, faceSamples.Count());

        // Future action hook — replace with real actions (door unlock, alert, etc.)
        OnPersonEnrolled(name);
        return person;
    }

    public async Task DeletePersonAsync(int personId)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var person = await db.Persons.FindAsync(personId);
        if (person != null)
        {
            db.Persons.Remove(person);
            await db.SaveChangesAsync();
            await _recognition.TrainAsync();
            _logger.LogInformation("Deleted person '{Name}' (id {Id}).", person.Name, personId);
        }
    }

    /// <summary>
    /// Converts a raw JPEG frame to a normalised, resized greyscale face sample suitable for LBPH.
    /// </summary>
    public static byte[] PrepareRoiJpeg(byte[] jpegData, Rect faceRect)
    {
        using var src = Cv2.ImDecode(jpegData, ImreadModes.Grayscale);
        var safeRect = new Rect(
            Math.Max(0, faceRect.X),
            Math.Max(0, faceRect.Y),
            Math.Min(faceRect.Width, src.Width - Math.Max(0, faceRect.X)),
            Math.Min(faceRect.Height, src.Height - Math.Max(0, faceRect.Y)));
        using var roi = new Mat(src, safeRect);
        using var resized = new Mat();
        Cv2.Resize(roi, resized, new Size(100, 100));
        Cv2.EqualizeHist(resized, resized);
        return resized.ToBytes(".jpg");
    }

    // ────── Future action hooks ──────

    /// <summary>Called when someone is successfully recognised during live detection.</summary>
    public void OnPersonRecognised(string name)
    {
        // TODO: Replace with real actions — e.g. signal door unlock, trigger alert, etc.
        _logger.LogDebug("[ACTION] Recognised: {Name}", name);
    }

    private void OnPersonEnrolled(string name)
    {
        _logger.LogInformation("[ACTION] Enrolled: {Name}", name);
    }
}
