namespace TramHub.Core.Shared;

public enum AiProvider
{
    Gemini = 1,
    OpenAi = 2,
    Anthropic = 3,
    OpenRouter = 4,
    Groq = 5,
    CustomOpenAi = 6,
}

/// <summary>Khóa AI của nền tảng (Super Admin quản lý), dùng chung cho mọi module. Khóa lưu dạng mã hóa.</summary>
public class AiKey
{
    public int Id { get; set; }
    public AiProvider NhaCungCap { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;

    /// <summary>Model TẠO ảnh (ảnh món bán); null = khóa này chỉ đọc ảnh. Tính tiền riêng nên phải khai rõ.</summary>
    public string? ModelTaoAnh { get; set; }

    /// <summary>Địa chỉ API tùy chỉnh cho nhà cung cấp chuẩn OpenAI-Compatible (Ollama, LiteLLM, vLLM, proxy...).</summary>
    public string? BaseUrl { get; set; }

    public string KhoaMaHoa { get; set; } = string.Empty;

    /// <summary>4 ký tự cuối để nhận biết khóa, không lộ khóa.</summary>
    public string? DuoiKhoa { get; set; }

    public bool DangBat { get; set; } = true;

    /// <summary>Số nhỏ dùng trước; khóa lỗi thì chuyển khóa kế tiếp.</summary>
    public int UuTien { get; set; } = 1;

    /// <summary>Thời điểm hết tạm nghỉ (khi bị HTTP 429 / hết hạn mức) — hệ thống bỏ qua khóa này đến hết mốc.</summary>
    public DateTime? TamNghiDen { get; set; }

    public int SoLanGoi { get; set; }
    public int SoLanLoi { get; set; }
    public DateTime? LanGoiCuoi { get; set; }
    public DateTime? LanLoiCuoi { get; set; }
    public string? LoiCuoi { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;
}

/// <summary>
/// Một loại việc AI đọc ảnh (do module định nghĩa, VD Loyalty đọc ảnh phiên sạc):
/// câu lệnh + lược đồ JSON kết quả. Bộ gọi AI của nền tảng không biết nghiệp vụ.
/// </summary>
/// <param name="Name">Tên lược đồ (chữ thường, gạch dưới) — OpenAI yêu cầu.</param>
/// <param name="Instruction">Câu lệnh cho AI.</param>
/// <param name="JsonSchema">JSON Schema của kết quả (structured output).</param>
/// <param name="Keys">Danh sách khóa JSON — nhắc thêm cho nhà cung cấp không nhận lược đồ.</param>
public sealed record AiVisionTask(string Name, string Instruction, string JsonSchema, IReadOnlyList<string> Keys)
{
    /// <summary>Câu lệnh kèm danh sách khóa JSON.</summary>
    public string InstructionWithKeys => $"{Instruction}\nChỉ trả về một đối tượng JSON với đúng các khóa: {string.Join(", ", Keys)}.";
}
