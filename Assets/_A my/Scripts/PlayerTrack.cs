using System;
using UnityEngine;
using System.IO;
using System.Globalization;

public class PlayerTrack : MonoBehaviour
{
    const double Interval = 10;
    StreamWriter writer;
    double started, nextSample, lastSample;
    public bool Recording => writer != null;
    public double Elapsed => Recording ? Time.realtimeSinceStartupAsDouble - started : 0;
    public event Action<string> Stopped;

    public void StartRecording(string path)
    {
        if (Recording || string.IsNullOrWhiteSpace(path)) return;
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите файл с расширением .csv.");
        writer = new StreamWriter(path, false, System.Text.Encoding.UTF8);
        try
        {
            writer.WriteLine("Секунда,координата x,координата y,координата z");
            started = Time.realtimeSinceStartupAsDouble;
            nextSample = Interval;
            LogPosition(0);
        }
        catch
        {
            var failed = writer;
            writer = null;
            failed.Dispose();
            throw;
        }
    }

    void LateUpdate()
    {
        if (!Recording) return;
        double elapsed = Elapsed;
        if (elapsed < nextSample) return;
        try
        {
            LogPosition(elapsed);
            nextSample = (Math.Floor(elapsed / Interval) + 1) * Interval;
        }
        catch (IOException e) { Close(e.Message); }
    }

    void LogPosition(double seconds)
    {
        Vector3 position = transform.position;
        writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2},{3:F2}",
            seconds, position.x, position.y, position.z));
        writer.Flush();
        lastSample = seconds;
    }

    public void StopRecording()
    {
        if (!Recording) return;
        string error = null;
        try
        {
            double elapsed = Elapsed;
            if (elapsed - lastSample >= .01) LogPosition(elapsed);
        }
        catch (IOException e) { error = e.Message; }
        Close(error);
    }

    void Close(string error)
    {
        var current = writer;
        writer = null;
        try { current.Dispose(); }
        catch (IOException e) { error = e.Message; }
        Stopped?.Invoke(error);
    }

    void OnDisable() => StopRecording();
}
