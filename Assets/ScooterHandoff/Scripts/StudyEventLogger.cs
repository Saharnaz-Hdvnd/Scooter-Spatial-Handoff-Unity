using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScooterHandoff
{
    public class StudyEventLogger : MonoBehaviour
    {
        [Tooltip("Use a study code, never a participant's name.")]
        public string participantCode = "PILOT";
        public string conditionLabel;
        public string taskLabel;
        private string logPath;

        public void BeginSession(string condition, string task)
        {
            conditionLabel = condition;
            taskLabel = task;
            string safeCode = string.IsNullOrWhiteSpace(participantCode) ? "UNSET" : participantCode;
            string safeCondition = string.IsNullOrWhiteSpace(conditionLabel) ? "UNSET" : conditionLabel;
            string folder = Path.Combine(Application.persistentDataPath, "ScooterHandoffLogs");
            Directory.CreateDirectory(folder);
            logPath = Path.Combine(folder, safeCode + "_" + safeCondition + "_" +
                DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.AppendAllText(logPath, "utc,participant,condition,task,event,actionId,phase,details\n");
            Debug.Log("Study event log: " + logPath);
        }

        public void Record(string eventName, string actionId, string phase, string details)
        {
            if (string.IsNullOrEmpty(logPath)) return;
            string row = string.Join(",", new[]
            {
                Csv(DateTime.UtcNow.ToString("o")),
                Csv(participantCode),
                Csv(conditionLabel),
                Csv(taskLabel),
                Csv(eventName),
                Csv(actionId),
                Csv(phase),
                Csv(details)
            }) + "\n";
            File.AppendAllText(logPath, row, Encoding.UTF8);
        }

        private static string Csv(string value)
        {
            value = value ?? string.Empty;
            return "\"" + value.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }
    }
}
