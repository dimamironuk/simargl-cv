using System.IO;
using System.Text;
using UnityEngine;

namespace Simargl.Flight
{

    public class DroneMotionMetadata : MonoBehaviour
    {
        public DroneFlightController flight;
        public string folder = "SimarglTelemetry";
        StreamWriter w;
        public int Sequence { get; set; }

        public void OpenSequence(int seq, string seasonName, string weatherName)
        {
            Close(); Sequence = seq;
            var dir = Path.Combine(Application.persistentDataPath, folder);
            Directory.CreateDirectory(dir);
            w = new StreamWriter(Path.Combine(dir, $"seq_{seq:D5}.jsonl"), false, new UTF8Encoding(false));
            w.WriteLine($"{{\"sequence\":{seq},\"season\":\"{seasonName}\",\"weather\":\"{weatherName}\"}}");
        }

        void LateUpdate()
        {
            if (w == null || flight == null) return;
            var p = transform.position; var v = flight.Velocity; var d = v.sqrMagnitude > 1e-4f ? v.normalized : transform.forward;
            w.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{{\"frame\":{0},\"t\":{1:F4},\"pos\":[{2:F3},{3:F3},{4:F3}],\"vel\":[{5:F3},{6:F3},{7:F3}],\"dir\":[{8:F4},{9:F4},{10:F4}],\"speed\":{11:F3}}}",
                Time.frameCount, Time.timeAsDouble, p.x, p.y, p.z, v.x, v.y, v.z, d.x, d.y, d.z, v.magnitude));
        }

        public void Close() { w?.Flush(); w?.Dispose(); w = null; }
        void OnDestroy() => Close();
    }
}
