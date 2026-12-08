using System.Text;

namespace EcoTrack.Api.Features.Imports;

public sealed class CsvFormatException(string message) : Exception(message);

/// <summary>Small RFC 4180 parser: quoted fields, escaped quotes (""), commas and line breaks inside quotes, BOM, CRLF.</summary>
public static class CsvParser
{
    public static List<(int Line, string[] Fields)> Parse(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var rows = new List<(int, string[])>();
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false, wasQuoted = false;
        int line = 1, rowStart = 1;

        void EndField() { fields.Add(wasQuoted ? sb.ToString() : sb.ToString().Trim()); sb.Clear(); wasQuoted = false; }
        void EndRow()
        {
            EndField();
            if (!(fields.Count == 1 && fields[0].Length == 0)) rows.Add((rowStart, fields.ToArray())); // skip blank lines
            fields = new List<string>();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else { if (c == '\n') line++; sb.Append(c); }
                continue;
            }
            switch (c)
            {
                case '"' when sb.ToString().Trim().Length == 0: inQuotes = true; wasQuoted = true; sb.Clear(); break;
                case ',': EndField(); break;
                case '\r': break;
                case '\n': EndRow(); line++; rowStart = line; break;
                default: sb.Append(c); break;
            }
        }
        if (inQuotes) throw new CsvFormatException("The file has an unterminated quoted field.");
        if (sb.Length > 0 || fields.Count > 0) EndRow();
        return rows;
    }
}
