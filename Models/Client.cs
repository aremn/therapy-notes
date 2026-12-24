using System;
using SQLite;

namespace AudioRecorderTrayApp.Models
{
    [Table("clients")]
    public class Client
    {
        [PrimaryKey]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        public string? RemoteId { get; set; }

        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;
        
        public bool IsDeleted { get; set; } = false;

        public override string ToString()
        {
            return Name;
        }
    }
}