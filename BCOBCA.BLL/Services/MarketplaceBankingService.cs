using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed class MarketplaceBankingService(ICommerceStore store,IConfiguration config)
{
    private Task<bool> IsAdmin(Guid actor,CancellationToken ct)=>store.Set<Account>().AnyAsync(a=>a.Id==actor&&a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin"),ct);
    private async Task RequireActive(Guid actor,CancellationToken ct)
    { if(!await store.Set<Account>().AnyAsync(a=>a.Id==actor&&a.Status==1,ct))throw new BusinessException("Tài khoản không được phép thao tác.",403); }
    private static void Reason(string value)
    { if(string.IsNullOrWhiteSpace(value)||value.Length>2000)throw new BusinessException("Cần lý do từ 1 đến 2.000 ký tự."); }
    private static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private void Audit(Guid actor,string action,string entity,Guid id,string? details=null)=>store.Set<AuditLog>().Add(new(){AccountId=actor,Action=action,EntityType=entity,EntityId=id,Details=details,CreatedAt=DateTimeOffset.UtcNow});
    private static MarketplaceBankView View(MarketplaceBankAccount b)=>new(b.Id,b.OwnerAccountId,b.StoreId,b.Purpose,b.BankName,b.MaskedAccountNumber,b.Status,b.ReviewReason,b.CreatedAt,b.VerifiedAt,b.Revision,b.VerificationProofId,b.VerifiedByAccountId);

    public async Task<Guid> CreateAsync(Guid actor,MarketplaceBankInput input,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await RequireActive(actor,ct);Reason(input.Reason);
        if(input.Id==Guid.Empty||input.Details==null||input.Purpose is not("SHOP_WITHDRAWAL" or "CUSTOMER_REFUND"))throw new BusinessException("Tài khoản thụ hưởng không hợp lệ.");
        if(input.Purpose=="SHOP_WITHDRAWAL")
        {
            if(input.StoreId==null||!await store.Set<Store>().AnyAsync(s=>s.Id==input.StoreId&&s.OwnerAccountId==actor&&s.StoreType==1&&s.DeletedAt==null,ct))throw new BusinessException("Không tìm thấy cửa hàng của bạn.",404);
        }
        else if(input.StoreId!=null||!await store.Set<User>().AnyAsync(u=>u.AccountId==actor,ct))throw new BusinessException("Không tìm thấy hồ sơ người nhận hoàn tiền.",404);
        var details=BankDataProtection.Validate(input.Details);var hash=Hash(input with{Details=details});
        var old=await store.Set<MarketplaceBankAccount>().AsNoTracking().SingleOrDefaultAsync(b=>b.Id==input.Id,ct);
        if(old!=null){if(old.OwnerAccountId!=actor||old.RequestHash!=hash)throw new BusinessException("Mã tài khoản đã được dùng cho nội dung khác.",409);return old.Id;}
        if(await store.Set<MarketplaceBankAccount>().CountAsync(b=>b.OwnerAccountId==actor&&b.Status!="REJECTED"&&b.Status!="REVOKED",ct)>=20)throw new BusinessException("Đã đạt giới hạn tài khoản ngân hàng đang sử dụng.",409);
        store.Set<MarketplaceBankAccount>().Add(new(){Id=input.Id,OwnerAccountId=actor,StoreId=input.StoreId,Purpose=input.Purpose,BankName=details.BankName,MaskedAccountNumber="****"+details.AccountNumber[^4..],DetailsEncrypted=BankDataProtection.Encrypt(config,details),RequestHash=hash,ReviewReason=input.Reason.Trim()});
        Audit(actor,"REQUEST_BANK_VERIFICATION","MarketplaceBankAccount",input.Id,JsonSerializer.Serialize(new{input.Reason,input.Purpose,input.StoreId}));await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return input.Id;
    }

    public async Task<MarketplaceBankView[]> AccountsAsync(Guid actor,Guid? owner,CancellationToken ct)
    {
        await RequireActive(actor,ct);var target=owner??actor;
        if(target!=actor&&!await IsAdmin(actor,ct))throw new BusinessException("Không có quyền xem tài khoản này.",403);
        var rows=await store.Set<MarketplaceBankAccount>().AsNoTracking().Where(b=>b.OwnerAccountId==target).OrderByDescending(b=>b.CreatedAt).Take(100).ToArrayAsync(ct);
        return rows.Select(View).ToArray();
    }
    public async Task<BankDetailsDto> DetailsAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireActive(actor,ct);var b=await store.Set<MarketplaceBankAccount>().AsNoTracking().SingleOrDefaultAsync(b=>b.Id==id,ct)??throw new BusinessException("Không tìm thấy tài khoản thụ hưởng.",404);
        if(b.OwnerAccountId!=actor&&!await IsAdmin(actor,ct))throw new BusinessException("Không có quyền xem tài khoản này.",403);
        var details=BankDataProtection.Decrypt(config,b.DetailsEncrypted);Audit(actor,"VIEW_BANK_DETAILS","MarketplaceBankAccount",id);await store.SaveChangesAsync(ct);return details;
    }
    public async Task<MarketplaceBankView> ReviewAsync(Guid actor,Guid id,BankVerificationInput input,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);if(!await IsAdmin(actor,ct))throw new BusinessException("Cần quyền quản trị tài chính.",403);Reason(input.Reason);
        var b=await store.Set<MarketplaceBankAccount>().SingleOrDefaultAsync(b=>b.Id==id,ct)??throw new BusinessException("Không tìm thấy tài khoản thụ hưởng.",404);
        var hash=Hash(input);
        if(b.Status==input.Status&&b.ReviewHash==hash)return View(b);
        if(b.Revision!=input.ExpectedRevision)throw new BusinessException("Tài khoản vừa thay đổi. Vui lòng tải lại.",409);
        if(!(b.Status=="PENDING"&&(input.Status is "VERIFIED" or "REJECTED")||b.Status=="VERIFIED"&&input.Status=="REVOKED"))throw new BusinessException("Chuyển trạng thái xác minh không hợp lệ.",409);
        if(input.Status=="VERIFIED"&&(!input.BankOwnershipVerified||input.Evidence==null))throw new BusinessException("Cần chứng từ và xác nhận đã kiểm tra quyền sở hữu tài khoản.",409);
        if(input.Evidence!=null)
        {
            var proof=AddProof(store,actor,b.OwnerAccountId,"BANK_ACCOUNT",id,input.Evidence);
            if(input.Status=="VERIFIED")b.VerificationProofId=proof.Id;
        }
        b.Status=input.Status;b.ReviewHash=hash;b.ReviewReason=input.Reason.Trim();b.Revision=Guid.NewGuid();
        if(input.Status=="VERIFIED"){b.VerifiedAt=DateTimeOffset.UtcNow;b.VerifiedByAccountId=actor;}
        Audit(actor,"BANK_"+input.Status,"MarketplaceBankAccount",id,JsonSerializer.Serialize(new{input.Reason,input.BankOwnershipVerified,b.VerificationProofId}));await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return View(b);
    }
    internal static MarketplaceFinancialProof AddProof(ICommerceStore store,Guid actor,Guid owner,string subject,Guid id,FinancialProofInput input)
    {
        CarrierCodRules.Evidence(input.Content,input.ContentType,input.FileName);
        var proof=new MarketplaceFinancialProof{SubjectType=subject,SubjectId=id,OwnerAccountId=owner,UploadedByAccountId=actor,FileName=input.FileName,ContentType=input.ContentType,Content=input.Content.ToArray(),Sha256=Convert.ToHexString(SHA256.HashData(input.Content))};
        store.Set<MarketplaceFinancialProof>().Add(proof);return proof;
    }
    public async Task<FinancialProofFile> ProofAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireActive(actor,ct);var proof=await store.Set<MarketplaceFinancialProof>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==id,ct)??throw new BusinessException("Không tìm thấy chứng từ.",404);
        if(proof.OwnerAccountId!=actor&&!await IsAdmin(actor,ct))throw new BusinessException("Không có quyền xem chứng từ.",403);
        Audit(actor,"VIEW_FINANCIAL_PROOF","MarketplaceFinancialProof",id);await store.SaveChangesAsync(ct);return new(proof.FileName,proof.ContentType,proof.Content);
    }
    public async Task<MarketplaceBankView> RegisterWithdrawalBankAsync(Guid actor,Guid withdrawalId,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        if(!await IsAdmin(actor,ct))throw new BusinessException("Cần quyền quản trị tài chính.",403);
        var data=await(from w in store.Set<ShopWithdrawal>().AsNoTracking() join s in store.Set<Store>().IgnoreQueryFilters() on w.StoreId equals s.Id where w.Id==withdrawalId select new{Withdrawal=w,Owner=s.OwnerAccountId}).SingleOrDefaultAsync(ct)??throw new BusinessException("Không tìm thấy yêu cầu rút tiền.",404);
        if(data.Withdrawal.Status is not("PENDING" or "APPROVED"))throw new BusinessException("Chỉ đăng ký xác minh cho yêu cầu rút tiền đang xử lý.",409);
        await MarketplaceLedger.CoordinateAsync(store,data.Withdrawal.StoreId,ct);
        var details=BankDataProtection.Validate(BankDataProtection.Decrypt(config,data.Withdrawal.DetailsEncrypted));
        var candidates=await store.Set<MarketplaceBankAccount>().AsNoTracking().Where(b=>b.OwnerAccountId==data.Owner&&b.StoreId==data.Withdrawal.StoreId&&b.Purpose=="SHOP_WITHDRAWAL"&&(b.Status=="PENDING"||b.Status=="VERIFIED")).ToArrayAsync(ct);
        var match=candidates.OrderByDescending(b=>b.Status=="VERIFIED").FirstOrDefault(b=>BankDataProtection.Decrypt(config,b.DetailsEncrypted)==details);
        if(match!=null)return View(match);
        if(candidates.Length>=20)throw new BusinessException("Cần rà soát các tài khoản đã đăng ký của cửa hàng.",409);
        var bank=new MarketplaceBankAccount{Id=Guid.NewGuid(),OwnerAccountId=data.Owner,StoreId=data.Withdrawal.StoreId,Purpose="SHOP_WITHDRAWAL",BankName=details.BankName,MaskedAccountNumber=data.Withdrawal.MaskedAccountNumber,DetailsEncrypted=data.Withdrawal.DetailsEncrypted,RequestHash=Hash(new{withdrawalId,data.Owner}),ReviewReason="Thông tin do shop đăng ký trong yêu cầu rút tiền. Chưa xác minh quyền sở hữu."};
        store.Set<MarketplaceBankAccount>().Add(bank);Audit(actor,"REGISTER_REQUESTED_WITHDRAWAL_BANK","MarketplaceBankAccount",bank.Id,JsonSerializer.Serialize(new{withdrawalId}));
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return View(bank);
    }
    public async Task<FinancialActionHistory[]> HistoryAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireActive(actor,ct);var owner=await store.Set<MarketplaceBankAccount>().Where(b=>b.Id==id).Select(b=>(Guid?)b.OwnerAccountId).SingleOrDefaultAsync(ct);
        if(owner==null)throw new BusinessException("Không tìm thấy tài khoản thụ hưởng.",404);
        if(owner!=actor&&!await IsAdmin(actor,ct))throw new BusinessException("Không có quyền xem lịch sử.",403);
        var events=await store.Set<AuditLog>().AsNoTracking().Where(a=>a.EntityType=="MarketplaceBankAccount"&&a.EntityId==id).OrderByDescending(a=>a.CreatedAt).Take(100)
            .Select(a=>new{a.Id,a.AccountId,a.Action,a.Details,a.CreatedAt,Actor=store.Set<Account>().Where(u=>u.Id==a.AccountId).Select(u=>u.Email).FirstOrDefault()??"Hệ thống"}).ToArrayAsync(ct);
        return events.Select(a=>new FinancialActionHistory(a.Id,a.AccountId,a.Actor,a.Action,AuditReason(a.Details),a.CreatedAt)).ToArray();
    }
    internal static string AuditReason(string? details)
    {
        if(string.IsNullOrEmpty(details))return "";
        try{using var json=JsonDocument.Parse(details);return json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty("Reason",out var reason)&&reason.ValueKind==JsonValueKind.String?reason.GetString()??"":"";}catch(JsonException){return "";}
    }
    public async Task<Guid[]> EvidenceAsync(Guid actor,string type,Guid id,CancellationToken ct)
    {
        await RequireActive(actor,ct);if(!await IsAdmin(actor,ct))throw new BusinessException("Cần quyền xem chứng từ tài chính.",403);
        if(type is not("RECEIPT" or "COMPENSATION"))throw new BusinessException("Loại chứng từ không hợp lệ.");
        return await store.Set<MarketplaceFinancialProof>().AsNoTracking().Where(p=>p.SubjectType==type&&p.SubjectId==id).OrderBy(p=>p.CreatedAt).Select(p=>p.Id).ToArrayAsync(ct);
    }
}
