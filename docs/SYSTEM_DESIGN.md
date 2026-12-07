# System Design — Clinic Appointment System

> رسم للحدود والفلو مبني على الكود الفعلي. انظر `PROJECT_ANALYSIS.md` للتفاصيل والإصدارات.

## 1. حدود النظام

```mermaid
flowchart LR
    FE[React / Vite SPA<br/>repo خارجي] -->|HTTPS + Bearer| API[Clinic.API]
    API --> APP[Clinic.Application<br/>MediatR / Validators / Events]
    APP --> DOMAIN[Clinic.Domain<br/>Entities]
    API --> INFRA[Clinic.Infrastructure]
    INFRA --> APP
    INFRA --> SQL[(SQL Server<br/>ClinicDb)]
    INFRA --> HF[Hangfire Server<br/>نفس الـ DB]
    INFRA --> LOG[Serilog<br/>Console + Files]
    API --> HEALTH[/health]
    API --> HANG[/hangfire]
```

اتجاه التبعية: `API → Infrastructure → Application → Domain` (و`API → Application` مباشرة).
`Clinic.Tests` يعتمد على `Application` فقط.

## 2. دورة حياة الطلب

```mermaid
sequenceDiagram
    participant C as Client
    participant M as Middleware pipeline
    participant Ctr as Controller
    participant P as MediatR pipeline
    participant H as Handler
    participant DB as SQL Server
    C->>M: HTTP request
    M->>M: Serilog → Exception handler → CORS → RateLimit → AuthN → AuthZ
    M->>Ctr: Route + model binding
    Ctr->>P: IMediator.Send(Command/Query)
    P->>P: Logging → AuditLogging → Validation
    P->>H: Handle(request, ct)
    H->>DB: LINQ / ExecuteUpdate / SaveChanges
    DB-->>H: data / concurrency result
    H-->>P: Result<T>
    P-->>Ctr: Result<T>
    Ctr-->>C: ToHttpResult() → 200/400/403/404/409
    Note over M: ValidationException → 400 ProblemDetails<br/>أي استثناء تاني → 500 ProblemDetails
```

## 3. فلو الحجز (أهم مسار في النظام)

```mermaid
flowchart TD
    A[POST /api/appointments] --> B[Validator: IDs > 0, time > UtcNow]
    B --> C[Handler: طبيب/مريض موجودين؟]
    C --> D{صاحب التوكن هو المريض أو Admin؟}
    D -- لا --> E[403 Forbidden]
    D -- نعم --> F[يوم غياب للدكتور؟]
    F -- نعم --> G[409 Conflict]
    F -- لا --> H[داخل ساعات الشغل؟ timeOfDay بين Start/End]
    H -- لا --> I[400 Outside working hours]
    H -- نعم --> J[(timeOfDay - StartTime) % SlotDurationMinutes == 0]
    J -- لا --> K[400 Invalid slot]
    J -- نعم --> L[الslot محجوز جوه التطبيق؟]
    L -- نعم --> M[409 Conflict]
    L -- لا --> N[INSERT + SaveChanges]
    N --> O{unique index (DoctorId, DateTime)<br/>where Status &lt;&gt; 4}
    O -- خالف --> P[409 من DbExceptionHelper]
    O -- نجح --> Q[AppointmentCreatedEvent]
    Q --> R[إيميل للمريض]
    Q --> S[Notification للدكتور]
    Q --> T[SMS للدكتور]
```

ملاحظة: الـ unique index هو مصدر الصححة، والفحص في الـ Handler مجرد تحسين.
`RowVersion` بيحمي عمليات الإلغاء/الإكمال من التعديل المتزامن.

## 4. فلو المصادقة وتجديد التوكن

```mermaid
sequenceDiagram
    participant C as Client
    participant A as AuthController
    participant I as IdentityService
    participant J as JwtTokenGenerator
    participant DB as RefreshTokens
    C->>A: POST /auth/login (email, password)
    A->>I: ValidateCredentialsAsync
    I-->>A: userId + roles
    A->>J: GenerateToken + GenerateRefreshToken
    A->>DB: insert SHA256(token), expires = +7d
    A-->>C: { accessToken, refreshToken }
    C->>A: POST /auth/refresh (بعد انتهاء الـ access)
    A->>DB: lookup by hash
    A->>A: رفض null / revoked / expired
    A->>I: email + roles
    A->>J: access token جديد + refresh جديد
    A->>DB: revoke القديم + insert الجديد
    A-->>C: زوج جديد
```

الـ roles بتتحقق على مستويين: `[Authorize(Roles=...)]` في الكنترولر + ownership check جوه الـ Handler.

## 5. الموديل العلائقي

```mermaid
erDiagram
    DEPARTMENT ||--o{ SPECIALIZATION : "يحتوي"
    SPECIALIZATION ||--o{ DOCTOR : "ينتمي إليه"
    DOCTOR ||--o{ APPOINTMENT : "يستقبل"
    PATIENT ||--o{ APPOINTMENT : "يحجز"
    APPOINTMENT ||--o| DOCTOR_RATING : "يُقيّم"
    DOCTOR ||--o{ DOCTOR_WORKING_HOUR : "يحدد"
    DOCTOR ||--o{ DOCTOR_UNAVAILABILITY : "يحجب"
    DOCTOR ||--o{ NOTIFICATION : "يستقبل"
    APPLICATION_USER ||--o| DOCTOR : "ApplicationUserId (بدون FK)"
    APPLICATION_USER ||--o| PATIENT : "ApplicationUserId (بدون FK)"
```

حالات الموعد: `Pending → Confirmed → Completed`، مع `Cancelled` و`NoShow` كمسارات بديلة.
التقييم متاح بعد `Completed` فقط. حذف الدكتور软-delete وبيخفي كل كياناته عن طريق global query filters.

## 6. مصادر قراءة المواعيد

| المسار | الصلاحية | المنطق |
|---|---|---|
| `GET /api/doctors/{id}/available-slots?date=` | anonymous | ساعات الشغل − الحجوزات غير الملغية − الميعاد الفات − أيام الغياب |
| `GET /api/clinics/day` | anonymous | `DoctorDayService` بيعمل batch للغياب/الساعات/الحجوزات ويحسب `Absent/Off/Working/Free` |
| `GET /api/AdminDashboard` | Admin | عدّ حسب الحالة + إيراد +Waiting list + نفس خدمة حالة الدكاترة |

`DoctorDayService.ComputeAsync` بيحسب slot totals لكل دكتور في يوم واحد، بس بيستخدم مدة الـ slot
من أول نافذة ساعات شغل (انظر `DoctorDayService.cs`).

## 7. المهام الدورية

```mermaid
flowchart LR
    HF[Hangfire SQL storage] --> J1[hourly: إلغاء Pending فات]
    HF --> J2[daily: حذف refresh tokens منتهية/ملغاة]
    J1 --> DB[(ClinicDb)]
    J2 --> DB
    HF --> D[/hangfire — Admin فقط/]
```

## 8. الإعدادات والـ secrets

| المتغير | المصدر | ملاحظة |
|---|---|---|
| `ConnectionStrings__DefaultConnection` | appsettings.json / env | SQL Server، `ClinicDb` |
| `JwtSettings__Secret` | env / user-secrets في Production | `ValidateJwtSecret` بيرفض placeholder/`DevOnly`/أقل من 32 حرف |
| `Cors__AllowedOrigins__0` | appsettings / env | `http://localhost:5173` افتراضيًا |
| `JwtSettings__ExpiryMinutes` | appsettings | 60 |
| `ASPNETCORE_ENVIRONMENT` | launchSettings / env | Development بيفعل Swagger + seeders |

مفيش Docker أو CI في المستودع؛ النشر بيعتمد على إعداد البيئة خارج الكود.
