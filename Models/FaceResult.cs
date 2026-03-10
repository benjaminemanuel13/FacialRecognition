namespace FacialRecognition.Models;

public class FaceResult
{
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public string Label { get; set; } = "Unknown";
    public double Confidence { get; set; }
    public bool IsKnown => Label != "Unknown";
}
