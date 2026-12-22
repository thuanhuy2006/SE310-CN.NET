// Script dùng chung cho mọi trang.

// Ô chọn tệp có data-max-mb: báo tệp quá cỡ ngay trên trình duyệt, để không phải chờ tải lên rồi mới bị từ chối.
document.addEventListener("change", (event) => {
    const input = event.target;
    if (!(input instanceof HTMLInputElement) || input.type !== "file" || !input.dataset.maxMb) return;
    const maxMb = Number(input.dataset.maxMb);
    const tooBig = [...input.files].find((file) => file.size > maxMb * 1024 * 1024);
    input.setCustomValidity(tooBig ? `Tệp "${tooBig.name}" vượt quá ${maxMb} MB. Hãy chọn tệp nhỏ hơn.` : "");
    if (tooBig) input.reportValidity();
});

// Đổi phiên bản Ebook sang Sách giấy sẽ xóa tệp PDF nên hỏi lại trước khi lưu.
document.addEventListener("submit", (event) => {
    const message = event.target.dataset?.confirmPhysical;
    if (message && event.target.elements["Format"]?.value === "Physical" && !confirm(message)) event.preventDefault();
});
