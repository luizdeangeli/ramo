using System;

using Avalonia.Controls;

namespace SourceGit.Views
{
    public static class AgentMenu
    {
        /// <summary>
        ///     Adds an item that asks something to the AI agent. Nothing is added when no agent was chosen in the preferences.
        /// </summary>
        public static bool AddAgentItem(this ItemsControl menu, Control owner, string header, Func<AI.CliAgent, ViewModels.AgentTask> create, bool light = false)
        {
            if (ViewModels.Preferences.Instance.AIAgent == AI.CliAgentType.None)
                return false;

            var item = new MenuItem();
            item.Header = App.Text(header);
            item.Icon = owner.CreateMenuIcon("Icons.AIAssist");
            item.Click += (_, e) =>
            {
                owner.RunAgent(create, light);
                e.Handled = true;
            };

            menu.Items.Add(item);
            return true;
        }

        /// <param name="light">For a short text, which can use the light model of the preferences.</param>
        public static void RunAgent(this Control owner, Func<AI.CliAgent, ViewModels.AgentTask> create, bool light = false)
        {
            var agent = FindAgent(light);
            if (agent != null)
                owner.ShowWindow(create(agent));
        }

        /// <summary>
        ///     Returns the chosen agent. When there is none, tells the user why.
        /// </summary>
        public static AI.CliAgent FindAgent(bool light = false)
        {
            var type = ViewModels.Preferences.Instance.AIAgent;
            var agent = ViewModels.Preferences.Instance.FindAIAgent(light);
            if (agent == null)
                Models.Notification.Send(null, App.Text(type switch
                {
                    AI.CliAgentType.None => "AIAgent.NotChosen",
                    AI.CliAgentType.Service => "Preferences.AI.Agent.NoService",
                    _ => "AIAgent.NotInstalled",
                }), true);
            return agent;
        }
    }
}
