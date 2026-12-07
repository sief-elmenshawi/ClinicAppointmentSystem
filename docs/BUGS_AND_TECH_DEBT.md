# Bugs & Tech Debt — سجل الحالة

> تم فحص وإصلاح البنود المذكورة أدناه والتحقق منها عبر البناء (`dotnet build`) والاختبارات (`dotnet test` — تشمل اختبارات تكاملية واختبارات قاعدة بيانات علائقية عبر SQLite).

## تم إصلاحه

| الشدة | البند | ما تم تنفيذه |
|---|---|---|
| High | `CreateSpecializationCommand` بدون `DepartmentId` | تم إضافة `DepartmentId` للأمر والـ Validator والتحقق من وجود القسم ومنع التكرار (`404`/`409`). |
| High | غياب الـ Roles/Admin Seeding في Production | فصل تهيئة الـ Roles عن الـ Demo Seed وتشغيلها عند الإقلاع مع قراءة بيانات الأدمن من الإعدادات وفحص `IdentityResult`. |
| High | ثغرات `RefreshToken` وغياب Logout | إضافة Validator، حماية التدوير بالتحديث الذري على الـ DB العلائقية، الاحتفاظ بالـ revoked tokens حتى `ExpiresAt` لكشف إعادة الاستخدام، وإضافة `POST /api/auth/logout`. |
| High | حزمة Preview لـ Redis | ترقية `Microsoft.Extensions.Caching.StackExchangeRedis` إلى `10.0.10` وتثبيت `SQLitePCLRaw.lib.e_sqlite3` على `2.1.14` (0 ثغرات معروفة). |
| High | أخطاء وتكرار `OutboxProcessor` | إضافة قفل `SemaphoreSlim` + `WITH (UPDLOCK, READPAST)` على SQL Server، ومنع تكرار إشعارات DB، وفصل إعادة محاولة الـ SMS (`SendDoctorSms`) مع نقاط متابعة وإعادة محاولة للـ Dead Letters. |
| High | فحص `AuditLoggingBehavior` وتنقيح البيانات | ربط `IsSuccessful` بـ `IResult.IsSuccess`، وإخفاء الحقول الحساسة وبيانات PII/PHI بشكل متعمق (`recursive`). |
| High | لوحة Hangfire بالمتصفح | دعم Basic Auth اختياري بجانب صلاحية `Admin` في `HangfireAdminAuthFilter`. |
| High | تكرار التخصصات في `CreateClinicCommand` | التحقق من التكرار في الطلب وفي قاعدة البيانات وإرجاع `409 Conflict`. |
| Medium | تجاهل `Result.IsSuccess` في الـ Controllers | توحيد الـ Controllers عبر `ApiControllerBase` واستخدام `ToHttpResult()` / `ToHttpActionResult()`. |
| Medium | تناقض `DateTime.Now` و`DateTime.UtcNow` | توحيد التوقيت عبر `IClinicClock` (`Clinic:TimeZoneId` اختياري). |
| Medium | تغطية اختبارات علائقية حقيقية | إضافة `RelationalDbTests` على SQLite In-Memory للتحقق من الـ Filtered Unique Index وForeign Keys و`ExecuteUpdateAsync`/`ExecuteDeleteAsync`. |
| Medium | `WaitingList` في Admin Dashboard وحالات المواعيد | إضافة `< dayEnd` و`AsNoTracking()`، ومنع `NoShow` من الإكمال/الإلغاء/إعادة الجدولة، واشتراط `Confirmed` قبل `Complete`. |
| Medium | `DbExceptionHelper` و`DoctorDayService` و`CacheService` | فحص أرقام أخطاء `SqlException` (2601/2627)، حساب الشيفتات المتعددة بدقة، وتنظيف مفاتيح الكاش المنتهية وتسجيل أخطاء Redis. |
| Medium | تعطيل حساب الطبيب المحذوف وتوحيد الفلاتر | إلغاء المواعيد والتوكنات وقفل حساب Identity في `DeleteDoctorCommandHandler`، وتوحيد `!Patient.IsDeleted` على `Appointment` و`DoctorRating`. |
| Low | تحسينات API والـ CI/CD | إضافة Swagger Bearer Auth، `ValidationProblemDetails` عبر `IProblemDetailsService`، مزودي Email/SMS عبر الإعدادات، Pagination موحد، CRUD إضافي، وGitHub Actions CI. |
