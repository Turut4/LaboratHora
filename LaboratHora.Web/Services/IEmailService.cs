namespace LaboratHora.Web.Services;

public interface IEmailService
{
    Task EnviarAsync(string para, string assunto, string html);
}
