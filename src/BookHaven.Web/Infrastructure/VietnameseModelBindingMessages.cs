using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace BookHaven.Web.Infrastructure;

/// <summary>Thông báo lỗi khi giá trị nhập không đọc được (bỏ trống ô số, gõ chữ vào ô số...), thay cho câu tiếng Anh mặc định.</summary>
public static class VietnameseModelBindingMessages
{
    public static void UseVietnamese(this DefaultModelBindingMessageProvider messages)
    {
        messages.SetValueMustNotBeNullAccessor(_ => "Vui lòng nhập thông tin này.");
        messages.SetMissingBindRequiredValueAccessor(name => $"Thiếu thông tin {name}.");
        messages.SetMissingKeyOrValueAccessor(() => "Vui lòng nhập thông tin này.");
        messages.SetMissingRequestBodyRequiredValueAccessor(() => "Yêu cầu không có nội dung.");
        messages.SetAttemptedValueIsInvalidAccessor((value, name) => $"Giá trị \"{value}\" không hợp lệ cho {name}.");
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"Giá trị \"{value}\" không hợp lệ.");
        messages.SetUnknownValueIsInvalidAccessor(name => $"Giá trị của {name} không hợp lệ.");
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Giá trị không hợp lệ.");
        messages.SetValueIsInvalidAccessor(value => $"Giá trị \"{value}\" không hợp lệ.");
        messages.SetValueMustBeANumberAccessor(name => $"{name} phải là số.");
        messages.SetNonPropertyValueMustBeANumberAccessor(() => "Giá trị phải là số.");
    }
}
