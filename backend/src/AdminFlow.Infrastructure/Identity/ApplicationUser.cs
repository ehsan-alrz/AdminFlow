using AdminFlow.Domain.Departments;
using Microsoft.AspNetCore.Identity;

namespace AdminFlow.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
}
