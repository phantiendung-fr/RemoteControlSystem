using Microsoft.Win32;

namespace RemoteControl.Agent
{
    public static class RegistryHelper
    {
        public static string SetValue(string rootStr, string path, string keyName, string value)
        {
            try
            {
                RegistryKey root = rootStr.ToUpper() switch
                {
                    "HKCU" => Registry.CurrentUser,
                    "HKLM" => Registry.LocalMachine,
                    "HKCR" => Registry.ClassesRoot,
                    "HKU" => Registry.Users,
                    "HKCC" => Registry.CurrentConfig,
                    _ => throw new ArgumentException($"Root registry không hợp lệ: {rootStr}")
                };

                using (RegistryKey? rk = root.OpenSubKey(path, true) ?? root.CreateSubKey(path, true))
                {
                    if (rk == null)
                        return $"Không thể tạo/mở key: {path}";

                    // Xác định kiểu dữ liệu
                    object regValue = value;

                    if (int.TryParse(value, out int intValue))
                        regValue = intValue;
                    else if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
                        regValue = 1;
                    else if (value.Equals("false", StringComparison.OrdinalIgnoreCase))
                        regValue = 0;
                    else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                             int.TryParse(value.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out int hexValue))
                        regValue = hexValue;

                    rk.SetValue(keyName, regValue);
                    return $"Registry OK: {rootStr}\\{path}\\{keyName} = {value}";
                }
            }
            catch (Exception ex)
            {
                return $"Lỗi Registry ({rootStr}\\{path}\\{keyName}): {ex.Message}";
            }
        }

        public static string GetValue(string rootStr, string path, string keyName)
        {
            try
            {
                RegistryKey root = rootStr.ToUpper() switch
                {
                    "HKCU" => Registry.CurrentUser,
                    "HKLM" => Registry.LocalMachine,
                    _ => throw new ArgumentException($"Root registry không hợp lệ: {rootStr}")
                };

                using (RegistryKey? rk = root.OpenSubKey(path))
                {
                    if (rk == null)
                        return $"Key không tồn tại: {path}";

                    var value = rk.GetValue(keyName);
                    return value?.ToString() ?? "(null)";
                }
            }
            catch (Exception ex)
            {
                return $"Lỗi đọc Registry: {ex.Message}";
            }
        }
    }
}