using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Ignite
{
    /// <summary>
    /// The sign-in task that measures every boot: "Ignite Boot Notifier (&lt;user SID&gt;)", so every account on the PC
    /// gets its own. Runs "Ignite.exe --boot" at this user's sign-in with normal rights. The installer calls
    /// --register and --unregister; no admin rights are needed for a task of your own.
    /// </summary>
    static class LogonTask
    {
        static string Name => "Ignite Boot Notifier (" + WindowsIdentity.GetCurrent().User?.Value + ")";
        static string User => Environment.UserDomainName + "\\" + Environment.UserName;
        static string Exe => Assembly.GetExecutingAssembly().Location;

        static dynamic Root()
        {
            dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            svc.Connect();
            return svc;
        }

        /// <summary>Creates or updates the task. Null on success, otherwise the error.</summary>
        public static string Register()
        {
            try
            {
                dynamic svc = Root();
                dynamic def = svc.NewTask(0);
                def.RegistrationInfo.Description = "Ignite: shows how long the PC took to boot once Windows is ready to use.";
                def.Principal.UserId = User;
                def.Principal.LogonType = 3;              // interactive token: only while this user is signed in
                def.Principal.RunLevel = 0;               // normal rights
                // Default (below normal) priority: Ignite should never compete with the startup it is timing.
                // The long limit is only a safety net: a card that waits for you to come back may stay up for hours.
                def.Settings.ExecutionTimeLimit = "PT24H";
                def.Settings.DisallowStartIfOnBatteries = false;
                def.Settings.StopIfGoingOnBatteries = false;
                def.Settings.MultipleInstances = 2;       // ignore new
                def.Settings.Enabled = true;
                dynamic trigger = def.Triggers.Create(9); // at logon
                trigger.UserId = User;
                dynamic action = def.Actions.Create(0);   // run a program
                action.Path = Exe;
                action.Arguments = "--boot";
                action.WorkingDirectory = Path.GetDirectoryName(Exe);
                svc.GetFolder("\\").RegisterTaskDefinition(Name, def, 6 /* create or update */, null, null, 3, null);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Deletes the task (a missing task is fine). Null on success, otherwise the error.</summary>
        public static string Unregister()
        {
            try
            {
                dynamic folder = Root().GetFolder("\\");
                try { folder.DeleteTask(Name, 0); }
                catch (FileNotFoundException) { }
                catch (COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { } // not found
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
