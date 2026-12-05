using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MemCleanerLegacy
{
    internal static class TaskSchedulerBridge
    {
        private const int CreateOrUpdate = 6;
        private const int InteractiveToken = 3;
        private const int EnumerateHidden = 1;

        public static void Register(string name, string xml, string userId)
        {
            object service = null;
            object folder = null;
            object registered = null;
            try
            {
                service = CreateService();
                Invoke(service, "Connect", Type.Missing, Type.Missing, Type.Missing, Type.Missing);
                folder = Invoke(service, "GetFolder", "\\");
                registered = Invoke(folder, "RegisterTask", name, xml, CreateOrUpdate, userId, null, InteractiveToken, null);
            }
            finally
            {
                Release(registered);
                Release(folder);
                Release(service);
            }
        }

        public static IDictionary<string, string> GetTaskDescriptions()
        {
            object service = null;
            object folder = null;
            object tasks = null;
            var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                service = CreateService();
                Invoke(service, "Connect", Type.Missing, Type.Missing, Type.Missing, Type.Missing);
                folder = Invoke(service, "GetFolder", "\\");
                tasks = Invoke(folder, "GetTasks", EnumerateHidden);
                var count = Convert.ToInt32(GetProperty(tasks, "Count"), CultureInfo.InvariantCulture);
                for (var index = 1; index <= count; index++)
                {
                    object task = null;
                    object definition = null;
                    object registration = null;
                    try
                    {
                        task = GetIndexedProperty(tasks, "Item", index);
                        var name = Convert.ToString(GetProperty(task, "Name"), CultureInfo.InvariantCulture);
                        definition = GetProperty(task, "Definition");
                        registration = GetProperty(definition, "RegistrationInfo");
                        var uri = Convert.ToString(GetProperty(registration, "URI"), CultureInfo.InvariantCulture);
                        var description = Convert.ToString(GetProperty(registration, "Description"), CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(name))
                        {
                            descriptions[name] = (uri ?? string.Empty) + "\n" + (description ?? string.Empty);
                        }
                    }
                    finally
                    {
                        Release(registration);
                        Release(definition);
                        Release(task);
                    }
                }
                return descriptions;
            }
            finally
            {
                Release(tasks);
                Release(folder);
                Release(service);
            }
        }

        public static void Delete(string name)
        {
            object service = null;
            object folder = null;
            try
            {
                service = CreateService();
                Invoke(service, "Connect", Type.Missing, Type.Missing, Type.Missing, Type.Missing);
                folder = Invoke(service, "GetFolder", "\\");
                Invoke(folder, "DeleteTask", name, 0);
            }
            finally
            {
                Release(folder);
                Release(service);
            }
        }

        private static object CreateService()
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type == null)
            {
                throw new COMException("Task Scheduler COM service is unavailable.");
            }
            var service = Activator.CreateInstance(type);
            if (service == null)
            {
                throw new COMException("Task Scheduler COM service could not be created.");
            }
            return service;
        }

        private static object Invoke(object target, string name, params object[] arguments)
        {
            return target.GetType().InvokeMember(
                name,
                BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance | BindingFlags.OptionalParamBinding,
                null,
                target,
                arguments,
                CultureInfo.InvariantCulture);
        }

        private static object GetProperty(object target, string name)
        {
            return target.GetType().InvokeMember(
                name,
                BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                null,
                CultureInfo.InvariantCulture);
        }

        private static object GetIndexedProperty(object target, string name, params object[] arguments)
        {
            return target.GetType().InvokeMember(
                name,
                BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                target,
                arguments,
                CultureInfo.InvariantCulture);
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                try
                {
                    Marshal.FinalReleaseComObject(value);
                }
                catch (InvalidComObjectException)
                {
                }
            }
        }
    }
}
