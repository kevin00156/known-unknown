using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Xunit;

namespace KnownUnknown.Tests
{
    // 插件用名字綁的遊戲內部欄位/方法(Bindings),對著安裝的遊戲 DLL 對一次。
    // 遊戲改版改名時編譯照樣過，不擋的話自動發版會發出一個裝了就停用的版本
    public class BindingsTests
    {
        // 遊戲 DLL 只在編譯時引用(不複製到輸出),執行時從遊戲資料夾找
        static BindingsTests()
        {
            string managed = Path.Combine(Environment.GetEnvironmentVariable("KU_GAME") ?? "/game", "Mortal_Data", "Managed");
            AssemblyLoadContext.Default.Resolving += (ctx, name) =>
            {
                string dll = Path.Combine(managed, name.Name + ".dll");
                return File.Exists(dll) ? ctx.LoadFromAssemblyPath(dll) : null;
            };
        }

        [Fact]
        public void GameStillHasEverythingThePluginBindsByName()
        {
            try
            {
                Bindings.Check();
            }
            catch (TypeInitializationException e)
            {
                throw e.InnerException ?? e;   // 靜態存取器接不上：看裡面是哪個欄位
            }
        }
    }
}
