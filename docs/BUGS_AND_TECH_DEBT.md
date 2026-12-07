# Bugs & Tech Debt — ملخص موثّق

> النتائج دي اتأكدت بقراءة الكود مباشرة في مراجعة سابقة. كل سطر فيه مسار وسبب.
> لا يوجد تعديل كود في هذا المستند.

## مؤكدة — تأثير مباشر

| الشدة | المكان | المشكلة والأثر | الإصلاح المقترح |
|---|---|---|---|
| High | `Clinic.Application/Features/Specializations/Commands/CreateSpecialization/CreateSpecializationCommand.cs:6` + `...Handler.cs:28` + `Clinic.Infrastructure/Persistence/Configurations/SpecializationConfiguration.cs:17-20` | الأمر مفيهوش `DepartmentId` والـ handler بيحفظ القيمة الافتراضية `0`، بينما الـ DB بيفرض FK NOT NULL → `POST /api/specializations` بيرجع 500 دايمًا. اختبار الـ InMemory بيمر لأنه مش بيفرض الـ FK. | ضيف `DepartmentId` للأمر والـ validator، وتحقق من وجود القسم قبل الحفظ، وضيف اختبار على EF relational أو تحقق من الـ FK. |
| High | `Clinic.API/Program.cs:100-107` + `Clinic.Infrastructure/Services/IdentityService.cs:28` | الـ seeders في Development فقط و`AddToRoleAsync` من غير فحص نتيجة → في Production مفيش roles أو Admin، وكل `[Authorize(Roles=...)]` + `/hangfire` مش هتشتغل. | اعمل تهيئة roles/admin دائمة (أو تحقق صريح عند الإقلاع) وتحقق من `IdentityResult`. |
| High | `Clinic.Application/Features/Auth/Commands/RefreshToken/RefreshTokenCommandHandler.cs:27` + `:29-38` + `Clinic.Infrastructure/Services/RefreshTokenCleanupService.cs:26` | مفيش validator فـ `RefreshToken=null` → 500؛ ومفيش كشف إعادة استخدام للـ token، والـ revoked rows بتتمسح يوميًا فبيضيع أثر السرقة؛ ومفيش logout. | Validator + إلغاء عائلة التوكنز عند replay + احتفظ بالـ revoked لفترة + endpoint للـ logout. |
| High | `Clinic.Infrastructure/Clinic.Infrastructure.csproj` (NU1903/NU1902) | `System.Security.Cryptography.Pkcs 9.0.4` معروف بثغرات (GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7) — ظهر في الـ build. | حدّث الحزمة/الـ transitive dependency وأعد `dotnet list package --vulnerable`. |
| Medium | `CreateAppointmentCommandValidator.cs:12` مقابل `CreateAppointmentCommandHandler.cs:49-58` و`AppointmentCleanupService.cs:24` و`RefreshTokenCleanupService.cs:23` | Validator بيقارن بـ `UtcNow` والباقي بـ `DateTime.Now` / `DateOnly.FromDateTime`. في أي timezone غير UTC: رفض حجوزات صح، وتأخير/تقديم انتهاء الصلاحية وتنظيف الحجوزات. | وحّد كل التواريخ على UTC (أو `TimeZoneInfo` صريح) في الـ validators والـ handlers والـ jobs. |
| Medium | `DoctorsController.cs:48,66,82,89`، `ClinicsController.cs:26,46`، `SpecializationsController.cs:32`، `AppointmentsController.cs:43` | `return Ok(result.Value)` من غير فحص `IsSuccess` → 200 بـ null بدل 404/403/409. | استخدم `result.ToHttpResult()`. |
| Medium | `Clinic.API/Program.cs:41-50` | الـ fixed-window limiter مفيهوش `Partitioner` → حد الـ 5 طلبات/دقيقة مشترك بين كل العملاء؛ عميل واحد يعطل login للكل. | `SetPartitioner` بـ IP أو userId. |
| Medium | `Clinic.Application/Common/PagedResult.cs:9` + كنترولرات paging | `TotalPages` بيقسم على `PageSize` من غير validation → `pageSize=0` أو سالب. | Validator/قيم افتراضية وحدود عليا لـ pageNumber/pageSize. |
| Medium | `RegisterCommandHandler.cs`، `CreatePatientCommandHandler.cs`، `CreateDoctorCommandHandler.cs` | إنشاء يوزر Identity ثم كيان من غير transaction → حساب يتيم لو فشل الحفظ. كمان `CreateDoctorCommand` مفيهوش PhoneNumber فإشعار الـ SMS مش هيوصل. | استخدم transaction/compensation وأضف PhoneNumber. |
| Medium | `AuditLoggingBehavior.cs:49,63,80-84` | `ChangeTracker.Clear()` في `finally` + حفظ الـ audit في `SaveChanges` منفصل؛ والـ redaction سطحي فـ `MedicalHistory`/`Notes`/`Comment` بتتسجل. | فصل الـ audit عن tracked entities، وحفظه داخل نفس الـ transaction، و redaction حسب نوع/اسم الحقل بشكل متكرر. |
| Medium | `GetAdminDashboardQueryHandler.cs:62-65` | الـ waiting list مفيهوش حد أعلى `< dayEnd` → حجوزات الأيام الجاية بتظهر في "قائمة اليوم". | أضف `&& a.AppointmentDateTime < dayEnd`. |
| Medium | `DbExceptionHelper.cs:14` | كشف التعارض بالبحث عن النص الإنجليزي "duplicate key" → فشل مع لغة SQL تانية أو provider تاني فيتحول 409 لـ 500. | تحقق من `SqlException.Number == 2601/2627` أو from provider-specific error code. |
| Medium | `TestApplicationDbContext.cs:26-29` | التعليق بيقول إن InMemory بيحاكي الـ unique index، لكنه مش بيفرضه → اختبار الحجز المزدوج بيختبر الـ app check بس. | أضف اختبار تكامل على SQL Server (أو provider علائقي) للـ constraint. |

## ملاحظات تصميم/تهذيب

- `Program.cs:127-130` بيسجّل الفشل من غير `Environment.ExitCode` غير صفري.
- `Program.cs:93-96` `UseHangfireDashboard` بعد `MapControllers` — شغال بس ترتيب غير معتاد.
- `Clinic.API.csproj:10-11` حزم Asp.Versioning مستخدمش؛ README بيذكرها كأنها مفعّلة.
- `AdminDashboardController` المسار الفعلي `/api/AdminDashboard` بينما التعليق بيقول `/api/admin/dashboard`.
- `CompleteAppointmentCommandHandler` / `MarkNoShowCommandHandler` بيسمحوا تغييرات حالة قبل موعد الموعد أو من حالات غير منطقية (مثل إكمال `Pending`)؛
  `RescheduleAppointmentCommandHandler` بينزل `Confirmed` لـ `Pending` من غير إشعار.
- `CreateClinicCommandHandler` مش بيتحقق من تكرار أسماء التخصصات عالميًا → ممكن DbUpdateException → 500.
- `Clinic.API.http` لسه بيشير لـ `/weatherforecast/` (endpoint غير موجود).
- مفيش CI/CD أو Docker في المستودع رغم إن README بيقدّم المشروع كـ production-grade.
