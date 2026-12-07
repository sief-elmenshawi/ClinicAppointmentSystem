# تحليل مشروع Clinic Appointment System

> تحليل مبني على الكود الفعلي في المستودع (Commit `127e931`)، بدون أي تعديل على الكود المصدري.
> التاريخ: 2026-11-28. المرجع الأساسي: `README.md`، ملفات `*.csproj`، `Program.cs`، مجلدات `Features/`.

## 1. فكرة المشروع

Backend (API) لنظام حجز مواعيد عيادة، مصمم كـ portfolio project. الواجهة الأمامية مشروع منفصل (
React + Vite + Tailwind) مذكور في `README.md:154-157` — مش موجود في هذا الريبو.
النظام بيدعم: تسجيل/دخول، أدوار Admin/Doctor/Patient، حجز وإدارة مواعيد، ساعات شغل وأيام غياب
للأطباء، تقييمات، إشعارات، عيادات/تخصصات، dashboard إداري، وحجم مهام دورية.

## 2. الستاك المستخدم (أرقام الإصدارات من ملفات csproj)

| البند | التقنية / الإصدار | الدليل |
|---|---|---|
| اللغة والـ runtime | C# / .NET 10 (المثبت محليًا `10.0.401`) | كل `*.csproj`، `dotnet --version` |
| Web framework | ASP.NET Core Web API بالـ Controllers | `Clinic.API/Clinic.API.csproj:1` |
| Architecture | Clean Architecture + Package-by-feature | هيكل المجلدات |
| CQRS / Messaging | MediatR `14.2.0` | `Clinic.Application.csproj:11` |
| Validation | FluentValidation `12.1.1` | `Clinic.Application.csproj:10` |
| ORM / DB | EF Core `10.0.10` + SQL Server | `Clinic.Infrastructure.csproj:23` |
| Identity | ASP.NET Core Identity + IdentityRole | `DependencyInjection.cs:28-36` |
| Auth | JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer` `10.0.10`) + `System.IdentityModel.Tokens.Jwt` `8.19.2` | csproj + `JwtTokenGenerator.cs` |
| Background jobs | Hangfire `1.8.24` (Core + SqlServer + AspNetCore) | `Clinic.Infrastructure.csproj:14-16` |
| Logging | Serilog `10.0.0` (Console + rolling file) | `Clinic.API.csproj:18-21`, `appsettings.json:14-35` |
| API docs | Swashbuckle `10.2.3` (Development فقط) | `Program.cs:73-77` |
| Health / compression | `/health` + response compression (Brotli/GZip) | `Program.cs:30-36,91` |
| Rate limiting | `AddFixedWindowLimiter("AuthPolicy")` — 5/دقيقة | `Program.cs:41-50` |
| Tests | xUnit `2.9.2`، Moq `4.20.72`، FluentAssertions `6.12.1`، EF InMemory `10.0.10` | `Clinic.Tests.csproj:11-16` |
| ملاحظة على الـ README | بيذكر `ApiVersioning` كستاك، لكن الحزم موجودة في csproj من غير أي `AddApiVersioning()` في `Program.cs` | `Clinic.API.csproj:10-11` |

لا يوجد Docker Compose / Dockerfile / CI workflow في المستودع (` .github/workflows/` فاضي).

## 3. الـ Solution والمشاريع واتجاه التبعيات

```
Clinic.Domain          (entities\ints\common — صفر تبعيات خارجية)
        ↑
Clinic.Application     (MediatR + FluentValidation + EF Core — يعتمد على Domain فقط)
        ↑                       ↑
Clinic.Infrastructure  (EF/Identity/Hangfire/JWT — يعتمد على Application)   Clinic.Tests (يعتمد على Application فقط)
        ↑
Clinic.API             (Web — يشير إلى Application + Infrastructure معًا)
```

- `Clinic.APISolution.slnx` بيضم 5 مشاريع.
- **مفيش Repository Pattern**: الـ abstraction هو `IApplicationDbContext` (
  `Clinic.Application/Interfaces/IApplicationDbContext.cs`) والـ Handlers بتستخدمه مباشرة.
- Interface تانية: `IIdentityService`، `IJwtTokenGenerator`، `ICurrentUserService`،
  `IEmailService`، `ISmsSender`، `IAppointmentCleanupService`، `IRefreshTokenCleanupService`.
- التبعية سليمة من ناحية Domain معزول، بس الـ API بيشير على Infrastructure مباشرة (مطلوب للـ DI والـ seeders).

## 4. هيكل الكود

```
Clinic.API/
  Program.cs                  الإقلاع + الـ middleware pipeline + seeding + Hangfire jobs
  Controllers/                8 كنترولرات رقيقة (MediatR فقط)
  Middlewares/ExceptionHandlingMiddleware.cs   ValidationException→400، الباقي→500 (ProblemDetails)
  ResultExtensions.cs         Result<T> → HTTP status
  HangfireAdminAuthFilter.cs  حماية /hangfire بدور Admin
  appsettings*.json
Clinic.Domain/
  Common/ (BaseEntity, ISoftDelete)  Enum/AppointmentStatus  Entities/ (11 كيان)
Clinic.Application/
  DependencyInjection.cs      MediatR + pipeline behaviors + validators
  Common/                     Result, PagedResult, JwtSettings, DoctorDayService,
                              Behaviors/ (Logging, Audit, Validation), Specifications/
  Interfaces/
  Features/<Area>/{Commands,Queries,Events}/   لكل use-case: Command/Query + Handler + DTO + Validator
  Areas: Admin, Appointments, Auth, Clinics, Doctors, Notifications, Patients, Specializations
Clinic.Infrastructure/
  DependencyInjection.cs      DbContext pool, Identity, JWT, Hangfire, health checks
  Persistence/                ApplicationDbContext + Configurations/ + Migrations/ + Seed/
  Services/                   JwtTokenGenerator, IdentityService, CurrentUserService,
                              EmailService, SmsSender, خدمتين للتنظيف
Clinic.Tests/                  9 اختبارات (xUnit + InMemory) على handlerين بس
```

النمط السائد: كل حالة استخدام ملفات قريبة من بعضها (`CreateAppointmentCommand`, `Validator`,
`Handler`) بدل مجلدات ضخمة منفصلة حسب النوع — أسهل في التوسع.

## 5. الإقلاع والـ middleware pipeline (`Clinic.API/Program.cs`)

الترتيب كما في الكود:

1. bootstrap Serilog (console فقط) ثم `WebApplication.CreateBuilder`.
2. تسجيل الخدمات: Controllers, Swagger, ProblemDetails, Compression, Infrastructure, Application,
   RateLimiter, CORS من `Cors:AllowedOrigins`.
3. `builder.Build()` ثم:
   `UseSerilogRequestLogging` → `ExceptionHandlingMiddleware` → Swagger (Development) →
   HTTPS redirect (غير Development) → `UseResponseCompression` → `UseCors` → `UseRateLimiter` →
   `UseAuthentication` → `UseAuthorization` → `MapControllers` → `MapHealthChecks("/health")` →
   `UseHangfireDashboard("/hangfire")` (بعد الـ mapping — شغال بس غير معتاد).
4.Development فقط: `RoleSeeder` → `AdminSeeder` → `ClinicSeeder`.
5. تسجيل وظيفتين دوريتين في Hangfire: `cancel-stale-appointments` (hourly)،
   `cleanup-refresh-tokens` (daily).
6. `app.Run()` داخل `try/catch` بيسجّل `Fatal` من غير رفع exit code.

الإعدادات: `appsettings.json` فيه connection string محلي `ClinicDb`، placeholder للـ JWT secret،
issuer/audience، 60 دقيقة، origin واحد `http://localhost:5173`، Serilog console + ملف يومي
(14 ملف محتفظ بيها). `appsettings.Development.json` فيه secret موسوم `DevOnly`،
و`DependencyInjection.ValidateJwtSecret` بيرفض أي secret قصير/placeholder أو `DevOnly` خارج Development.

## 6. سطح الـ API (من الـ attributes في `Clinic.API/Controllers/`)

| Controller | المسارات | الصلاحية |
|---|---|---|
| `AuthController` | `POST /api/auth/login`, `/refresh`, `/register` | anonymous + RateLimit `AuthPolicy` |
| `AppointmentsController` | `GET /api/appointments` (فلاتر + paging)، `POST`، `PUT {id}/complete`, `PUT {id}/confirm`, `PUT {id}/no-show`, `PUT {id}/reschedule`, `DELETE {id}/cancel`, `GET doctor/{doctorId}`, `GET patient/{patientId}`, `POST {id}/rate` | `[Authorize]` للكل؛ Admin للقائمة؛ Doctor لـ complete/confirm/no-show |
| `DoctorsController` | `POST`، `GET me`، `GET` (paged)، `POST {doctorId}/working-hours`، `POST {doctorId}/unavailability`، `DELETE {id}`، `GET {doctorId}/available-slots`، `GET by-specialization/{id}`، `GET {doctorId}/ratings` | Admin للإضافة/التعديل/الحذف، Doctor لـ `me`، anonymous للباقي |
| `PatientsController` | `POST`، `GET me` | Admin / أي مستخدم مسجل |
| `ClinicsController` | `GET`، `GET day`، `POST` | anonymous للقراءة، Admin للإضافة |
| `SpecializationsController` | `GET` (paged)، `POST` | anonymous / Admin |
| `NotificationsController` | `GET`، `PUT read-all` | Doctor فقط |
| `AdminDashboardController` | `GET` (التاريخ اختياري) | Admin فقط — المسار الفعلي `/api/AdminDashboard` |
| إضافي | `/health`، `/hangfire` | anonymous / Admin (_filter_) |

الكنترولرات كلها بتعمل `IMediator.Send(...)` فقط — مفيش منطق أعمال فيها.

## 7. طبقة التطبيق (CQRS)

- كل Command/Query بيروح لـ `MediatR`، والـ pipeline (`Application/DependencyInjection.cs:16-22`) بالترتيب:
  **LoggingBehavior → AuditLoggingBehavior → ValidationBehavior** ثم الـ Handler.
- `ValidationBehavior` بيجمع كل أخطاء `IValidator<TRequest>` ويرمي `ValidationException` موحّدة،
  والـ middleware بيرجعها كـ 400 ProblemDetails.
- `AuditLoggingBehavior` بيسجّل كل Request اسمه ينتهي بـ `Command` في جدول `AuditLogs`
  مع redaction لأسماء الحقول اللي فيها password/token/secret (سطحية فقط).
- النتيجة `Result<T>` (`Common/Result.cs`) تحمل `IsSuccess` و`Value` و`Error` و`ErrorType`
  (`BadRequest/NotFound/Forbidden/Conflict`)، والـ `ResultExtensions.ToHttpResult()` بيترجمها
  إلى 200/400/403/404/409. بعض الكنترولرات بيتجاهلوا الـ Result ويرجعوا `Ok(result.Value)`.
- الأحداث: `AppointmentCreatedEvent` → إيميل للمريض + `Notification` للدكتور + SMS (stub)،
  و`AppointmentConfirmedEvent` → إيميل للمريض.

## 8. البيانات والـ ORM

الكيانات (`Clinic.Domain/Entities/`):

```
Department (عيادة) ──< Specialization ──< Doctor ──< Appointment ──< DoctorRating
                                          ├──< DoctorWorkingHour
                                          ├──< DoctorUnavailability
                                          └──< Notification
Patient ──< Appointment / DoctorRating
ApplicationUser (Identity) ──(ApplicationUserId، بدون FK)── Doctor / Patient
RefreshToken (hash)  |  AuditLog  (مستقلين)
```

- `BaseEntity`: `Id` + `CreatedAt = UtcNow`. `Appointment` فيه `RowVersion` (`[Timestamp]`) للـ optimistic concurrency.
- `ISoftDelete` على Doctor وPatient، مع global query filters في `ApplicationDbContext` بتخفي كمان
  الكيانات المرتبطة بدكتور محذوف.
- قيود مهمة من `Persistence/Configurations/`:
  - unique filtered index على `(DoctorId, AppointmentDateTime)` حيث `Status <> 4` (Cancelled) —
    الضمان الحقيقي ضد الحجز المزدوج.
  - unique على `(DoctorId, Date)` في `DoctorUnavailability`، و`AppointmentId` في `DoctorRating`،
    و`Name` في `Department`/`Specialization`، و`Token` في `RefreshTokens`.
  - فهارس مركّبة `(Status, AppointmentDateTime)`، `(PatientId, AppointmentDateTime)`،
    `(DoctorId, DayOfWeek)`، `(DoctorId, CreatedAt)`، `ExpiresAt`.
- الحالة: `Pending=1, Confirmed=2, Completed=3, Cancelled=4, NoShow=5`.
- التاريخ: 8 migrations (من `20260718125632_InitialCreate` لـ `20260912231937_AddRefreshTokenIndexes`)
  + `ApplicationDbContextModelSnapshot`؛ واحدة منهم (`20260719010319_AddQueryFiltersForDoctorRelations`)
  فاضية Up/Down لأن الـ filters على مستوى الـ model.
- `Seed/` بيزرع Roles + admin@clinic.com + 7 عيادات/14 دكتور في Development فقط.

## 9. المصادقة والصلاحيات

1. `POST /api/auth/login` → `IdentityService.ValidateCredentialsAsync` → JWT بـ claims
   (`NameIdentifier`, `Email`, `Role`) موقّع HMAC-SHA256 لمدة `ExpiryMinutes`،
   + refresh token عشوائي 64 بايت (Base64) يُخزن كـ SHA-256 لمدة 7 أيام.
2. `POST /api/auth/refresh` → البحث بالـ hash، رفض المحذوف/المنتهي، إصدار access token جديد،
   وإلغاء القديم + إدراج جديد (rotation).
3. `JwtBearer` بيتحقق من issuer/audience/lifetime/signing key في `Infrastructure/DependencyInjection.cs:59-71`.
4. الأدوار متحصلة بـ `[Authorize(Roles = "...")]` على الكنترولرات، وفوق ذلك الـ Handlers بيعملوا
   ownership checks (المريض/الدكتور صاحب السجل أو Admin).
5. `HangfireAdminAuthFilter` بيسمح بلوحة Hangfire لـ Admin مسجّل.
6. CORS من config، rate limiting على الـ auth، refresh tokens مجزّأة في قاعدة البيانات.

## 10. الشغل في الخلفية وإشعارات

- Hangfire بيستخدم نفس قاعدة `ClinicDb` للتخزين، والـ server مضاف في الـ DI.
- كل ساعة: إلغاء `Pending` اللي ميعادها فات.
- كل يوم: حذف refresh tokens المنتهية/الملغاة.
- إشعارات الحجز: event handler بيرسل إيميل (stub عبر Serilog)، بيضيف صف في `Notifications`،
  وبيبعت SMS (stub). `EmailService`/`SmsSender` مجرد تسجيل في اللوج لحين ربط مزود حقيقي.

## 11. الاختبارات والأوامر

```bash
dotnet build Clinic.API/Clinic.API.csproj
dotnet run --project Clinic.API                      # http://localhost:5136
dotnet test Clinic.Tests/Clinic.Tests.csproj         # 9/9 نجحوا عند التحقق
```

9 اختبارات: 7 لحجز المواعيد (نجاح، طبيب/مريض غير موجودين، خارج ساعات الشغل، محاذاة خاطئة،
تعارض، نشر الـ event) + 2 لإنشاء تخصص. كلها على EF InMemory مع مocketing للـ Identity والـ Publisher.
الاختبارات **ما بtgطيش** الـ auth، الـ validators، الـ ownership/IDOR، الـ dashboard، باقي الـ commands،
أو القيود العلائقية الحقيقية.

> ملاحظة تشغيلية: أثناء التحقق فشل بناء الحل لأن عملية `Clinic.API` كانت شغالة وماسكة DLLs
> (MSB3027/MSB3021). دي مش مشكلة كود — وقّف التطبيق ثم أعد الـ build.

## 12. حقائق / استنتاجات / أسئلة مفتوحة

**حقائق مؤكدة من الكود:** كل ما سبق مذكور مع مساره. تم تشغيل الاختبارات فعليًا (9/9).

**استنتاجات:** الاعتماد على global query filters للـ soft delete بيخفي البيانات في كل الاستعلامات،
لكن الـ `ApplicationUserId` مش FK حقيقي (مفيش حذف متسلسل من Identity).

**أسئلة مفتوحة:**
- هل فيه environment إنتاج فعلي؟ الـ seeders Development فقط، ومفيش أي توثيق لإنشاء roles/admin في Production.
- مين هيربط `EmailService`/`SmsSender` بمزودين حقيقيين، ومين هيضيف CI/CD أو Docker؟
- هل التوقيت المعتمد UTC ولا محلي؟ الكود مخلوط بين الاثنين.

## 13. ملخص المخاطر المؤكدة

مفصّلة في الرد السابق و`docs/BUGS_AND_TECH_DEBT.md`. أبرزها:
`CreateSpecialization` بيحفظ `DepartmentId=0` مع FK إلزامي، غياب إعداد الأدوار في Production،
خلط UTC/local، تجاهل `Result` في كنترولرات، rate limiter مشترك بين كل العملاء،
وحزمة `System.Security.Cryptography.Pkcs 9.0.4` المعرضة لثغرة (NU1903).
