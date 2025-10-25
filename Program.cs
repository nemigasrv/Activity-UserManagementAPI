using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using FluentValidation;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog for structured logging
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/user-api-.txt", rollingInterval: RollingInterval.Day)
    .Enrich.FromLogContext()
    .CreateLogger();

builder.Host.UseSerilog();

// Add services to the container
builder.Services.AddOpenApi();

// Register validators
builder.Services.AddScoped<IValidator<UserCreateDto>, UserCreateDtoValidator>();
builder.Services.AddScoped<IValidator<UserUpdateDto>, UserUpdateDtoValidator>();
builder.Services.AddScoped<IValidator<UserPatchDto>, UserPatchDtoValidator>();

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// 1. Error handling middleware (catch all exceptions)
app.UseMiddleware<ErrorHandlingMiddleware>();

app.UseHttpsRedirection();
app.UseCors();

// 2. HTTP request/response logging middleware (log all requests)
app.UseMiddleware<HttpLoggingMiddleware>();

// Thread-safe in-memory user storage - O(1) lookups
var users = new ConcurrentDictionary<int, User>();
var nextId = 1;

// Initialize with sample data
users.TryAdd(1, new User
{
    Id = 1,
    FirstName = "John",
    LastName = "Doe",
    Email = "john.doe@company.com",
    Department = "IT",
    Role = "Software Engineer",
    HireDate = new DateOnly(2020, 1, 15),
    IsActive = true
});
nextId = 2;

users.TryAdd(2, new User
{
    Id = 2,
    FirstName = "Jane",
    LastName = "Smith",
    Email = "jane.smith@company.com",
    Department = "HR",
    Role = "HR Manager",
    HireDate = new DateOnly(2019, 3, 10),
    IsActive = true
});
nextId = 3;

users.TryAdd(3, new User
{
    Id = 3,
    FirstName = "Mike",
    LastName = "Johnson",
    Email = "mike.johnson@company.com",
    Department = "IT",
    Role = "System Administrator",
    HireDate = new DateOnly(2021, 6, 1),
    IsActive = true
});
nextId = 4;

// GET: Retrieve all users with pagination, filtering, and search
app.MapGet("/users", (
    int page = 1,
    int pageSize = 10,
    string? department = null,
    bool? isActive = null,
    string? search = null) =>
{
    Log.Information("GET /users - Page: {Page}, PageSize: {PageSize}, Department: {Department}, IsActive: {IsActive}, Search: {Search}",
        page, pageSize, department, isActive, search);

    // Validate pagination parameters
    if (page < 1) page = 1;
    if (pageSize < 1) pageSize = 10;
    if (pageSize > 100) pageSize = 100; // Max 100 items per page

    var query = users.Values.AsEnumerable();

    // Apply filters
    if (!string.IsNullOrWhiteSpace(department))
    {
        query = query.Where(u => u.Department.Equals(department, StringComparison.OrdinalIgnoreCase));
    }

    if (isActive.HasValue)
    {
        query = query.Where(u => u.IsActive == isActive.Value);
    }

    // Apply search
    if (!string.IsNullOrWhiteSpace(search))
    {
        search = search.ToLower();
        query = query.Where(u =>
            u.FirstName.ToLower().Contains(search) ||
            u.LastName.ToLower().Contains(search) ||
            u.Email.ToLower().Contains(search) ||
            u.Role.ToLower().Contains(search));
    }

    var totalCount = query.Count();
    var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

    var paginatedUsers = query
        .OrderBy(u => u.Id)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToList();

    return Results.Ok(new
    {
        data = paginatedUsers,
        pagination = new
        {
            page,
            pageSize,
            totalCount,
            totalPages
        }
    });
})
.WithName("GetAllUsers")
.WithDescription("Retrieve a list of all users with pagination, filtering, and search");

// GET: Retrieve a specific user by ID
app.MapGet("/users/{id}", (int id) =>
{
    Log.Information("GET /users/{Id}", id);

    if (users.TryGetValue(id, out var user))
    {
        return Results.Ok(user);
    }

    Log.Warning("User with ID {Id} not found", id);
    return Results.NotFound(new { message = $"User with ID {id} not found" });
})
.WithName("GetUserById")
.WithDescription("Retrieve a specific user by their ID");

// POST: Add a new user
app.MapPost("/users", async (UserCreateDto newUserDto, IValidator<UserCreateDto> validator) =>
{
    Log.Information("POST /users - Creating user with email: {Email}", newUserDto.Email);

    // Validate input
    var validationResult = await validator.ValidateAsync(newUserDto);
    if (!validationResult.IsValid)
    {
        Log.Warning("Validation failed for POST /users: {Errors}", validationResult.Errors);
        return Results.ValidationProblem(validationResult.ToDictionary());
    }

    // Check for duplicate email (case-insensitive)
    var sanitizedEmail = InputSanitizer.SanitizeEmail(newUserDto.Email);
    if (users.Values.Any(u => u.Email.Equals(sanitizedEmail, StringComparison.OrdinalIgnoreCase)))
    {
        Log.Warning("Attempt to create user with duplicate email: {Email}", sanitizedEmail);
        return Results.Conflict(new { message = "A user with this email already exists" });
    }

    // Generate new ID atomically
    var newId = Interlocked.Increment(ref nextId) - 1;

    var user = new User
    {
        Id = newId,
        FirstName = InputSanitizer.Sanitize(newUserDto.FirstName),
        LastName = InputSanitizer.Sanitize(newUserDto.LastName),
        Email = sanitizedEmail,
        Department = InputSanitizer.Sanitize(newUserDto.Department),
        Role = InputSanitizer.Sanitize(newUserDto.Role),
        HireDate = newUserDto.HireDate ?? DateOnly.FromDateTime(DateTime.Now),
        IsActive = true
    };

    users.TryAdd(newId, user);

    Log.Information("User created successfully with ID: {Id}", newId);
    return Results.Created($"/users/{user.Id}", user);
})
.WithName("CreateUser")
.WithDescription("Add a new user to the system");

// PUT: Update an existing user's details
app.MapPut("/users/{id}", async (int id, UserUpdateDto updatedUserDto, IValidator<UserUpdateDto> validator) =>
{
    Log.Information("PUT /users/{Id}", id);

    // Validate input
    var validationResult = await validator.ValidateAsync(updatedUserDto);
    if (!validationResult.IsValid)
    {
        Log.Warning("Validation failed for PUT /users/{Id}: {Errors}", id, validationResult.Errors);
        return Results.ValidationProblem(validationResult.ToDictionary());
    }

    if (!users.TryGetValue(id, out var user))
    {
        Log.Warning("User with ID {Id} not found for update", id);
        return Results.NotFound(new { message = $"User with ID {id} not found" });
    }

    // Check for duplicate email (excluding current user)
    var sanitizedEmail = InputSanitizer.SanitizeEmail(updatedUserDto.Email);
    if (users.Values.Any(u => u.Id != id && u.Email.Equals(sanitizedEmail, StringComparison.OrdinalIgnoreCase)))
    {
        Log.Warning("Attempt to update user {Id} with duplicate email: {Email}", id, sanitizedEmail);
        return Results.Conflict(new { message = "A user with this email already exists" });
    }

    // Update user properties
    user.FirstName = InputSanitizer.Sanitize(updatedUserDto.FirstName);
    user.LastName = InputSanitizer.Sanitize(updatedUserDto.LastName);
    user.Email = sanitizedEmail;
    user.Department = InputSanitizer.Sanitize(updatedUserDto.Department);
    user.Role = InputSanitizer.Sanitize(updatedUserDto.Role);
    user.HireDate = updatedUserDto.HireDate;
    user.IsActive = updatedUserDto.IsActive;

    Log.Information("User {Id} updated successfully", id);
    return Results.Ok(user);
})
.WithName("UpdateUser")
.WithDescription("Update an existing user's details");

// PATCH: Partially update a user
app.MapMethods("/users/{id}", new[] { "PATCH" }, async (int id, UserPatchDto patchDto, IValidator<UserPatchDto> validator) =>
{
    Log.Information("PATCH /users/{Id}", id);

    // Validate input
    var validationResult = await validator.ValidateAsync(patchDto);
    if (!validationResult.IsValid)
    {
        Log.Warning("Validation failed for PATCH /users/{Id}: {Errors}", id, validationResult.Errors);
        return Results.ValidationProblem(validationResult.ToDictionary());
    }

    if (!users.TryGetValue(id, out var user))
    {
        Log.Warning("User with ID {Id} not found for patch", id);
        return Results.NotFound(new { message = $"User with ID {id} not found" });
    }

    // Update only provided fields
    if (!string.IsNullOrWhiteSpace(patchDto.FirstName))
        user.FirstName = InputSanitizer.Sanitize(patchDto.FirstName);

    if (!string.IsNullOrWhiteSpace(patchDto.LastName))
        user.LastName = InputSanitizer.Sanitize(patchDto.LastName);

    if (!string.IsNullOrWhiteSpace(patchDto.Email))
    {
        var sanitizedEmail = InputSanitizer.SanitizeEmail(patchDto.Email);
        if (users.Values.Any(u => u.Id != id && u.Email.Equals(sanitizedEmail, StringComparison.OrdinalIgnoreCase)))
        {
            Log.Warning("Attempt to patch user {Id} with duplicate email: {Email}", id, sanitizedEmail);
            return Results.Conflict(new { message = "A user with this email already exists" });
        }
        user.Email = sanitizedEmail;
    }

    if (!string.IsNullOrWhiteSpace(patchDto.Department))
        user.Department = InputSanitizer.Sanitize(patchDto.Department);

    if (!string.IsNullOrWhiteSpace(patchDto.Role))
        user.Role = InputSanitizer.Sanitize(patchDto.Role);

    if (patchDto.HireDate.HasValue)
        user.HireDate = patchDto.HireDate.Value;

    if (patchDto.IsActive.HasValue)
        user.IsActive = patchDto.IsActive.Value;

    Log.Information("User {Id} patched successfully", id);
    return Results.Ok(user);
})
.WithName("PatchUser")
.WithDescription("Partially update a user's details");

// DELETE: Remove a user by ID
app.MapDelete("/users/{id}", (int id) =>
{
    Log.Information("DELETE /users/{Id}", id);

    if (users.TryRemove(id, out var deletedUser))
    {
        Log.Information("User {Id} deleted successfully", id);
        return Results.NoContent();
    }

    Log.Warning("User with ID {Id} not found for deletion", id);
    return Results.NotFound(new { message = $"User with ID {id} not found" });
})
.WithName("DeleteUser")
.WithDescription("Remove a user from the system");

app.Run();

// User model
public class User
{
    public int Id { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string Department { get; set; }
    public required string Role { get; set; }
    public DateOnly HireDate { get; set; }
    public bool IsActive { get; set; }
}

// DTO for creating a new user
public class UserCreateDto
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string Department { get; set; }
    public required string Role { get; set; }
    public DateOnly? HireDate { get; set; }
}

// DTO for updating a user
public class UserUpdateDto
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string Department { get; set; }
    public required string Role { get; set; }
    public DateOnly HireDate { get; set; }
    public bool IsActive { get; set; }
}

// DTO for partial updates
public class UserPatchDto
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? Department { get; set; }
    public string? Role { get; set; }
    public DateOnly? HireDate { get; set; }
    public bool? IsActive { get; set; }
}

// FluentValidation Validators
public class UserCreateDtoValidator : AbstractValidator<UserCreateDto>
{
    public UserCreateDtoValidator()
    {
        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("First name is required")
            .Length(1, 50).WithMessage("First name must be between 1 and 50 characters")
            .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("First name contains invalid characters");

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Last name is required")
            .Length(1, 50).WithMessage("Last name must be between 1 and 50 characters")
            .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("Last name contains invalid characters");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Invalid email format")
            .Length(5, 100).WithMessage("Email must be between 5 and 100 characters");

        RuleFor(x => x.Department)
            .NotEmpty().WithMessage("Department is required")
            .Length(1, 50).WithMessage("Department must be between 1 and 50 characters")
            .Must(BeValidDepartment).WithMessage("Invalid department. Valid departments: IT, HR, Finance, Marketing, Sales, Operations");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("Role is required")
            .Length(1, 100).WithMessage("Role must be between 1 and 100 characters");

        RuleFor(x => x.HireDate)
            .Must(BeValidHireDate).WithMessage("Hire date cannot be in the future or before year 2000");
    }

    private bool BeValidDepartment(string department)
    {
        var validDepartments = new[] { "IT", "HR", "Finance", "Marketing", "Sales", "Operations" };
        return validDepartments.Contains(department, StringComparer.OrdinalIgnoreCase);
    }

    private bool BeValidHireDate(DateOnly? hireDate)
    {
        if (!hireDate.HasValue) return true; // Optional field
        return hireDate.Value >= new DateOnly(2000, 1, 1) && hireDate.Value <= DateOnly.FromDateTime(DateTime.Now);
    }
}

public class UserUpdateDtoValidator : AbstractValidator<UserUpdateDto>
{
    public UserUpdateDtoValidator()
    {
        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("First name is required")
            .Length(1, 50).WithMessage("First name must be between 1 and 50 characters")
            .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("First name contains invalid characters");

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Last name is required")
            .Length(1, 50).WithMessage("Last name must be between 1 and 50 characters")
            .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("Last name contains invalid characters");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Invalid email format")
            .Length(5, 100).WithMessage("Email must be between 5 and 100 characters");

        RuleFor(x => x.Department)
            .NotEmpty().WithMessage("Department is required")
            .Length(1, 50).WithMessage("Department must be between 1 and 50 characters")
            .Must(BeValidDepartment).WithMessage("Invalid department. Valid departments: IT, HR, Finance, Marketing, Sales, Operations");

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("Role is required")
            .Length(1, 100).WithMessage("Role must be between 1 and 100 characters");

        RuleFor(x => x.HireDate)
            .Must(BeValidHireDate).WithMessage("Hire date cannot be in the future or before year 2000");
    }

    private bool BeValidDepartment(string department)
    {
        var validDepartments = new[] { "IT", "HR", "Finance", "Marketing", "Sales", "Operations" };
        return validDepartments.Contains(department, StringComparer.OrdinalIgnoreCase);
    }

    private bool BeValidHireDate(DateOnly hireDate)
    {
        return hireDate >= new DateOnly(2000, 1, 1) && hireDate <= DateOnly.FromDateTime(DateTime.Now);
    }
}

public class UserPatchDtoValidator : AbstractValidator<UserPatchDto>
{
    public UserPatchDtoValidator()
    {
        When(x => x.FirstName != null, () =>
        {
            RuleFor(x => x.FirstName)
                .Length(1, 50).WithMessage("First name must be between 1 and 50 characters")
                .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("First name contains invalid characters");
        });

        When(x => x.LastName != null, () =>
        {
            RuleFor(x => x.LastName)
                .Length(1, 50).WithMessage("Last name must be between 1 and 50 characters")
                .Matches(@"^[a-zA-Z\s'-]+$").WithMessage("Last name contains invalid characters");
        });

        When(x => x.Email != null, () =>
        {
            RuleFor(x => x.Email)
                .EmailAddress().WithMessage("Invalid email format")
                .Length(5, 100).WithMessage("Email must be between 5 and 100 characters");
        });

        When(x => x.Department != null, () =>
        {
            RuleFor(x => x.Department)
                .Length(1, 50).WithMessage("Department must be between 1 and 50 characters")
                .Must(BeValidDepartment!).WithMessage("Invalid department. Valid departments: IT, HR, Finance, Marketing, Sales, Operations");
        });

        When(x => x.Role != null, () =>
        {
            RuleFor(x => x.Role)
                .Length(1, 100).WithMessage("Role must be between 1 and 100 characters");
        });

        When(x => x.HireDate.HasValue, () =>
        {
            RuleFor(x => x.HireDate)
                .Must(BeValidHireDate).WithMessage("Hire date cannot be in the future or before year 2000");
        });
    }

    private bool BeValidDepartment(string department)
    {
        var validDepartments = new[] { "IT", "HR", "Finance", "Marketing", "Sales", "Operations" };
        return validDepartments.Contains(department, StringComparer.OrdinalIgnoreCase);
    }

    private bool BeValidHireDate(DateOnly? hireDate)
    {
        if (!hireDate.HasValue) return true;
        return hireDate.Value >= new DateOnly(2000, 1, 1) && hireDate.Value <= DateOnly.FromDateTime(DateTime.Now);
    }
}

// Input Sanitizer to prevent XSS
public static class InputSanitizer
{
    public static string Sanitize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;

        // Remove potentially dangerous characters
        return HtmlEncoder.Default.Encode(input.Trim());
    }

    public static string SanitizeEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return email;

        return email.Trim().ToLowerInvariant();
    }
}

// HTTP Request/Response Logging Middleware
public class HttpLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<HttpLoggingMiddleware> _logger;

    public HttpLoggingMiddleware(RequestDelegate next, ILogger<HttpLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Capture request details
        var method = context.Request.Method;
        var path = context.Request.Path;
        var startTime = DateTime.UtcNow;

        // Log incoming request
        _logger.LogInformation("→ Incoming Request: {Method} {Path}", method, path);

        // Continue processing the request
        await _next(context);

        // Capture response details
        var statusCode = context.Response.StatusCode;
        var duration = DateTime.UtcNow - startTime;

        // Log response with status code
        _logger.LogInformation("← Response: {Method} {Path} → {StatusCode} ({Duration}ms)",
            method, path, statusCode, duration.TotalMilliseconds);
    }
}

// Error Handling Middleware
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unhandled exception occurred");
            await HandleExceptionAsync(context, ex);
        }
    }

    private static Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;

        var response = new
        {
            error = "An internal server error occurred",
            message = exception.Message,
            timestamp = DateTime.UtcNow
        };

        return context.Response.WriteAsJsonAsync(response);
    }
}

// Make the Program class accessible to test projects
public partial class Program { }
