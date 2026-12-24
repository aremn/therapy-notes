using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Models;
using SQLite;

namespace AudioRecorderTrayApp.Services
{
    public static class DatabaseService
    {
        private static readonly SemaphoreSlim Lock = new(1, 1);
        private static SQLiteAsyncConnection? _db;
        private static readonly string DbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "local.db");
        public static SQLiteAsyncConnection Db => _db ?? throw new InvalidOperationException("Database not initialized");

        public static async Task InitializeAsync()
        {
            await Lock.WaitAsync();
            try
            {
                if (_db != null)
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
                var db = new SQLiteAsyncConnection(DbPath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
                await db.CreateTableAsync<Client>();
                _db = db;
            }
            finally
            {
                Lock.Release();
            }
        }
    }
}
