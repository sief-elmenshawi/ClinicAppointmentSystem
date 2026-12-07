namespace Clinic.Application.Common;

public static class AppMessages
{
    private static bool IsAr => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

    public static string DoctorNotFound => IsAr ? "الطبيب غير موجود." : "Doctor not found.";
    public static string PatientNotFound => IsAr ? "المريض غير موجود." : "Patient not found.";
    public static string DepartmentNotFound => IsAr ? "القسم غير موجود." : "Department not found.";
    public static string AppointmentNotFound => IsAr ? "الموعد غير موجود." : "Appointment not found.";
    public static string SpecializationNotFound => IsAr ? "التخصص غير موجود." : "Specialization not found.";
    public static string DoctorProfileNotFound => IsAr ? "لا يوجد ملف طبيب مرتبط بهذا الحساب." : "Doctor profile not found.";
    public static string NoDoctorProfileLinked => IsAr ? "لا يوجد ملف طبيب مرتبط بهذا الحساب." : "No doctor profile linked to this account.";
    public static string NoPatientProfileLinked => IsAr ? "لا يوجد ملف مريض مرتبط بهذا الحساب." : "No patient profile linked to this account.";

    public static string Unauthorized => IsAr ? "غير مصرح." : "Unauthorized.";
    public static string LoginFailed => IsAr ? "فشل تسجيل الدخول." : "Login failed.";
    public static string InvalidCredentials => IsAr ? "البريد الإلكتروني أو كلمة المرور غير صحيحة." : "Invalid email or password.";
    public static string InvalidOrExpiredRefreshToken => IsAr ? "رمز التحديث غير صالح أو منتهي الصلاحية." : "Invalid or expired refresh token.";
    public static string UserAccountNoLongerAvailable => IsAr ? "حساب المستخدم لم يعد متاحًا." : "User account is no longer available.";
    public static string RegistrationFailed => IsAr ? "فشل إنشاء الحساب." : "Registration failed.";
    public static string FailedToCreateUserAccount => IsAr ? "فشل إنشاء حساب المستخدم." : "Failed to create user account.";

    public static string NotAuthorizedToBookForPatient => IsAr ? "غير مصرح لك بالحجز لهذا المريض." : "You are not authorized to book for this patient.";
    public static string DoctorUnavailableOnDate => IsAr ? "الطبيب غير متاح في هذا التاريخ." : "The doctor is unavailable on this date.";
    public static string OutsideWorkingHours => IsAr ? "هذا الوقت خارج ساعات عمل الطبيب." : "This time is outside the doctor's working hours.";
    public static string InvalidAppointmentSlot => IsAr ? "وقت الموعد غير صالح." : "Invalid appointment time slot.";
    public static string SlotAlreadyBooked => IsAr ? "هذا الموعد محجوز بالفعل." : "This slot is already booked.";
    public static string SlotJustBooked => IsAr ? "تم حجز هذا الموعد للتو من قبل شخص آخر. يرجى اختيار موعد آخر." : "This slot was just booked by someone else. Please choose another slot.";
    public static string NewSlotJustBooked => IsAr ? "تم حجز الموعد الجديد للتو من قبل شخص آخر." : "The new slot was just booked by someone else.";
    public static string NewSlotAlreadyBooked => IsAr ? "الموعد الجديد محجوز بالفعل." : "The new slot is already booked.";

    public static string NotAuthorizedToCancelAppointment => IsAr ? "غير مصرح لك بإلغاء هذا الموعد." : "You are not authorized to cancel this appointment.";
    public static string CannotCancelCompletedAppointment => IsAr ? "لا يمكن إلغاء موعد مكتمل." : "Cannot cancel a completed appointment.";
    public static string AppointmentAlreadyCancelled => IsAr ? "الموعد ملغى بالفعل." : "Appointment is already cancelled.";
    public static string CannotCancelNoShowAppointment => IsAr ? "لا يمكن إلغاء موعد مسجل كعدم حضور." : "Cannot cancel a no-show appointment.";

    public static string NotAuthorizedToRescheduleAppointment => IsAr ? "غير مصرح لك بإعادة جدولة هذا الموعد." : "You are not authorized to reschedule this appointment.";
    public static string CannotRescheduleAppointment => IsAr ? "لا يمكن إعادة جدولة هذا الموعد." : "Cannot reschedule this appointment.";

    public static string NotAuthorizedToCompleteAppointment => IsAr ? "غير مصرح لك بإكمال هذا الموعد." : "You are not authorized to complete this appointment.";
    public static string CannotCompleteCancelledAppointment => IsAr ? "لا يمكن إكمال موعد ملغى." : "Cannot complete a cancelled appointment.";
    public static string AppointmentAlreadyCompleted => IsAr ? "الموعد مكتمل بالفعل." : "Appointment is already completed.";
    public static string CannotCompleteNoShowAppointment => IsAr ? "لا يمكن إكمال موعد مسجل كعدم حضور." : "Cannot complete a no-show appointment.";

    public static string CanOnlyConfirmOwnAppointments => IsAr ? "يمكنك تأكيد مواعيدك فقط." : "You can only confirm your own appointments.";
    public static string OnlyPendingCanBeConfirmed => IsAr ? "يمكن تأكيد المواعيد المعلقة فقط." : "Only pending appointments can be confirmed.";

    public static string CanOnlyUpdateOwnAppointments => IsAr ? "يمكنك تحديث مواعيدك فقط." : "You can only update your own appointments.";
    public static string CannotMarkAsNoShow => IsAr ? "لا يمكن تحديد هذا الموعد كعدم حضور." : "Cannot mark this appointment as no-show.";

    public static string NotAuthorizedToRateAppointment => IsAr ? "غير مصرح لك بتقييم هذا الموعد." : "You are not authorized to rate this appointment.";
    public static string CanOnlyRateCompleted => IsAr ? "يمكنك تقييم المواعيد المكتملة فقط." : "You can only rate completed appointments.";
    public static string AlreadyRated => IsAr ? "لقد قمت بتقييم هذا الموعد بالفعل." : "You have already rated this appointment.";
    public static string AppointmentAlreadyRated => IsAr ? "تم تقييم هذا الموعد بالفعل." : "This appointment has already been rated.";

    public static string NotAuthorizedToViewAppointments => IsAr ? "غير مصرح لك بعرض هذه المواعيد." : "You are not authorized to view these appointments.";
    public static string AppointmentModifiedConflict => IsAr ? "تم تعديل هذا الموعد بواسطة طلب آخر. يرجى التحديث والمحاولة مرة أخرى." : "This appointment was modified by another request. Please refresh and try again.";

    public static string UnavailabilityDateAlreadyExists => IsAr ? "هذا التاريخ محدد بالفعل كغير متاح." : "This date is already marked as unavailable.";
    public static string WorkingHourOverlap => IsAr ? "هذا الوقت يتداخل مع وقت عمل موجود." : "This time overlaps with an existing working hour.";

    public static string ClinicNameAlreadyExists => IsAr ? "اسم العيادة موجود بالفعل." : "Clinic name already exists.";
    public static string SpecializationAlreadyExists => IsAr ? "التخصص موجود بالفعل." : "Specialization already exists.";
    public static string DuplicateSpecializationInRequest => IsAr ? "توجد أسماء تخصصات مكررة في الطلب." : "Duplicate specialization names in request.";

    public static string ValidationError => IsAr ? "خطأ في التحقق من البيانات." : "Validation Error";
    public static string UnexpectedError => IsAr ? "حدث خطأ غير متوقع." : "An unexpected error occurred.";

    public static string AppointmentIdMismatch => IsAr ? "معرّف الموعد غير متطابق." : "Appointment ID mismatch.";
    public static string DoctorIdMismatch => IsAr ? "معرّف الطبيب غير متطابق." : "Doctor ID mismatch.";

    // Validation messages
    public static string AppointmentMustBeInFuture => IsAr ? "يجب أن يكون الموعد في المستقبل." : "Appointment must be in the future.";
    public static string EndTimeAfterStart => IsAr ? "يجب أن يكون وقت الانتهاء بعد وقت البدء." : "End time must be after start time.";
    public static string SlotDurationRange => IsAr ? "مدة الفترة يجب أن تكون بين 10 و 120 دقيقة." : "Slot duration must be between 10 and 120 minutes.";
    public static string DateOfBirthMustBePast => IsAr ? "يجب أن يكون تاريخ الميلاد في الماضي." : "Date of birth must be in the past.";
    public static string ClinicNameRequired => IsAr ? "اسم العيادة مطلوب." : "Clinic name is required.";
    public static string SpecializationNameRequired => IsAr ? "اسم التخصص مطلوب." : "Specialization name is required.";
    public static string RefreshTokenRequired => IsAr ? "رمز التحديث مطلوب." : "Refresh token is required.";
    public static string OutboxMessageNotFound => IsAr ? "رسالة الـ Outbox غير موجودة." : "Outbox message not found.";
    public static string OnlyConfirmedCanBeCompleted => IsAr ? "يمكن إكمال المواعيد المؤكدة فقط." : "Only confirmed appointments can be completed.";
    public static string ClinicHasSpecializations => IsAr ? "لا يمكن حذف عيادة تحتوي على تخصصات." : "Cannot delete a clinic that has specializations.";
    public static string SpecializationHasDoctors => IsAr ? "لا يمكن حذف تخصص مرتبط بأطباء." : "Cannot delete a specialization that has doctors.";
    public static string WorkingHourNotFound => IsAr ? "فترة العمل غير موجودة." : "Working hour not found.";
    public static string UnavailabilityNotFound => IsAr ? "سجل الإجازة غير موجود." : "Unavailability record not found.";
    public static string EmailNotConfirmed => IsAr ? "يرجى تأكيد بريدك الإلكتروني قبل تسجيل الدخول." : "Please confirm your email address before logging in.";
    public static string PasswordComplexity => IsAr
        ? "كلمة المرور يجب أن تحتوي على 6 أحرف على الأقل وتتضمن حرفًا كبيرًا وحرفًا صغيرًا ورقمًا."
        : "Password must be at least 6 characters and contain uppercase, lowercase, and a digit.";
}
