using System;
using System.Text;
using System.Text.Json;
using OpenAI.Chat;

namespace SourceGit.AI
{
    public static class ChatTools
    {
        public static readonly ChatTool GetDetailChangesInFile = ChatTool.CreateFunctionTool(
            "GetDetailChangesInFile",
            "Get the detailed changes in the specified file.",
            BinaryData.FromBytes(Encoding.UTF8.GetBytes("""
            {
                "type": "object",
                "properties": {
                    "file": {
                        "type": "string",
                        "description": "The path to the file, as in the given list. For renamed or copied files, the new path."
                    }
                 },
                 "required": ["file"]
            }
            """)), false);

        public static ToolChatMessage Process(ChatToolCall call, DiffPackage package, bool includeSensitive, Action<string> output)
        {
            using var doc = JsonDocument.Parse(call.FunctionArguments);

            if (call.FunctionName.Equals(GetDetailChangesInFile.FunctionName))
            {
                var hasFile = doc.RootElement.TryGetProperty("file", out var filePath);
                if (!hasFile)
                    throw new ArgumentException("file", "The file argument is required");

                // Only what was already read and checked can be sent, whatever the path that was asked for.
                var wasRead = package.TryRead(filePath.GetString(), includeSensitive, out var text);
                output?.Invoke($"{(wasRead ? "Read changes in file" : "Not sent")}: {filePath.GetString()}");
                return new ToolChatMessage(call.Id, text);
            }

            throw new NotSupportedException($"The tool {call.FunctionName} is not supported");
        }
    }
}
