using System;

using Avalonia.Controls;

namespace SourceGit.Views
{
    public static class AgentMenu
    {
        /// <summary>
        ///     Adds an item that asks something to the AI agent. Nothing is added when no agent was chosen in the preferences.
        /// </summary>
        public static bool AddAgentItem(this ItemsControl menu, Control owner, string header, Func<AI.CliAgent, ViewModels.AgentTask> create)
        {
            if (ViewModels.Preferences.Instance.AIAgent == AI.CliAgentType.None)
                return false;

            var item = new MenuItem();
            item.Header = App.Text(header);
            item.Icon = owner.CreateMenuIcon("Icons.AIAssist");
            item.Click += (_, e) =>
            {
                owner.RunAgent(create);
                e.Handled = true;
            };

            menu.Items.Add(item);
            return true;
        }

        public static void RunAgent(this Control owner, Func<AI.CliAgent, ViewModels.AgentTask> create)
        {
            var agent = FindAgent();
            if (agent != null)
                owner.ShowWindow(create(agent));
        }

        /// <summary>
        ///     Returns the chosen agent. When there is none, tells the user why.
        /// </summary>
        public static AI.CliAgent FindAgent()
        {
            var type = ViewModels.Preferences.Instance.AIAgent;
            var agent = ViewModels.Preferences.Instance.FindAIAgent();
            if (agent == null)
                Models.Notification.Send(null, App.Text(type == AI.CliAgentType.None ? "AIAgent.NotChosen" : "AIAgent.NotInstalled"), true);
            return agent;
        }
    }
}
