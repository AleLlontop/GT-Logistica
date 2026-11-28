using GT.Application.Viajes;
using GT.Application.Facturacion;
using GT.Application.Liquidaciones;
using GT.Application.Proveedores;
using GT.Application.Caja;
using GT.Application.Pagos;

namespace GT.SeedDemo;

public sealed partial class Dataset
{
    // Independiente de Random(15015), que conserva la secuencia del dataset anterior.
    internal static readonly int[] HistoricalCounts=[98,112,88,72,95,119,126,134,121,115];
    static readonly int[] HistoricalExpenseCounts=[7,8,6,5,7,9,9,10,9,8];
    static readonly decimal[] HistoricalRates=[1m,1.018m,1.041m,1.047m,1.075m,1.098m,1.131m,1.148m,1.177m,1.194m];
    async Task HistoricalOperations()
    {
        var randomHistory=new Random(202510);
        var date=new DateOnly(2025,10,1);
        int serial=0, invoice=0, supplierInvoice=0;
        clock.At(date);
        int cash=Ok(await Get<AbrirCaja>().EjecutarAsync(new(25000000m),actor)).Caja!.Id;
        for(int period=0;period<HistoricalCounts.Length;period++,date=date.AddMonths(1))
        {
            var completed=new List<(int Id,int Client,int Carrier)>();
            for(int i=0;i<HistoricalCounts[period];i++,serial++)
            {
                var day=date.AddDays(i%24);
                clock.At(day);
                int client=i%5==0?0:i%9==0?1:(i*7+period)%30;
                int driver=5+(i*7+period)%37;
                int carrier=driverCarriers[driver];
                int vehicle=carriers.IndexOf(carrier);
                var route=Presentation.Routes[client%Presentation.Routes.Length];
                decimal baseRate=420000m+(client%6)*30000m+(client%3)*18000m;
                decimal net=decimal.Round((baseRate*HistoricalRates[period]+randomHistory.Next(0,100)*5000m)/100m,0,MidpointRounding.AwayFromZero)*100m;
                decimal amount=decimal.Round(net*1.21m,2,MidpointRounding.AwayFromZero);
                var trip=Ok(await Get<CrearViaje>().EjecutarAsync(new(clients[client],day,route.Origin,route.Destination,$"0026-{serial+1:00000000}",Presentation.Cargo[client%Presentation.Cargo.Length],amount),actor));
                int id=trip.Viaje!.Id;
                Ok(await Get<AsignarChoferYVehiculo>().EjecutarAsync(id,new(drivers[driver],vehicles[vehicle])));
                Ok(await Get<PonerViajeEnCurso>().EjecutarAsync(id,actor));
                Ok(await Get<RendirViaje>().EjecutarAsync(id,new(true),actor));
                completed.Add((id,client,carrier));
            }
            var issue=date.AddDays(24);
            clock.At(issue);
            foreach(var group in completed.GroupBy(x=>x.Client))
            {
                var f=Ok(await Get<EmitirFactura>().EjecutarAsync(new(clients[group.Key],"facturaA","original","cuentaCorriente",date.Month,date.Year,issue,$"9026-{++invoice:00000000}","Servicios de transporte y distribución","15015000000001",issue,issue,null,group.Select(x=>x.Id).ToArray(),true),actor));
                if((group.Key+period)%6!=0)
                {
                    var paid=period==0 && group.Key%4==0 ? issue.AddDays(2)
                        : period==9 && group.Key%5==1 ? new DateOnly(2026,9,6)
                        : issue.AddDays(12+(group.Key%3)*5);
                    clock.At(paid);
                    Ok(await Get<RegistrarCobro>().EjecutarAsync(f.Factura!.Id,new(paid),actor));
                }
                clock.At(issue);
            }
            foreach(var group in completed.GroupBy(x=>x.Carrier))
            {
                clock.At(issue);
                int carrierIndex=carriers.IndexOf(group.Key);
                if((carrierIndex+period*3)%7==0)continue;
                var l=Ok(await Get<GenerarLiquidacion>().EjecutarAsync(new(group.Key,date.Month,date.Year,group.Select(x=>x.Id).ToArray()),actor));
                if(carrierIndex<10 && (carrierIndex+period)%2==0)
                {
                    decimal net=decimal.Round(l.Liquidacion!.ImporteTotal/1.21m,2,MidpointRounding.AwayFromZero);
                    var supplier=await Get<CargarFacturaProveedor>().EjecutarAsync(new(providers[20+carrierIndex],$"0027-{period*10+carrierIndex+1:00000000}",issue,"Servicios de transporte de cargas",net,"15015000000002",issue.AddDays(15),l.Liquidacion.Id),Attachment(false),issue);
                    if((carrierIndex+period)%4!=0)
                    {
                        var paid=issue.AddDays(8);
                        clock.At(paid);
                        int key=period*10+carrierIndex;
                        MedioEntrada[] means=[new ChequeEntrada(Key(70000+key),supplier.ImporteTotal,banks[key%banks.Count],$"{41000000+key:00000000}",paid,paid.AddDays(20),"Pago de fletes")];
                        var order=await Get<GenerarOrdenProveedor>().EjecutarAsync(new(Key(80000+key),providers[20+carrierIndex],paid,"Pago de fletes",[supplier.Id],means,supplier.ImporteTotal,true),actor,true);
                        if(order.EstadoHttp!=201)throw new InvalidOperationException("No se creó la orden de pago de fletes histórica.");
                    }
                    continue;
                }
                if((carrierIndex+period)%5!=0)
                {
                    var paid=issue.AddDays(8);
                    clock.At(paid);
                    Ok(await Get<RegistrarOrdenDePago>().EjecutarAsync(l.Liquidacion!.Id,new(paid,l.Liquidacion.ImporteTotal,true),actor));
                }
            }
            for(int j=0;j<HistoricalExpenseCounts[period];j++)
            {
                var day=date.AddDays(5+j*2);
                clock.At(day);
                int provider=providers[(period*3+j)%20];
                var supplier=await Get<CargarFacturaProveedor>().EjecutarAsync(new(provider,$"0026-{++supplierInvoice:00000000}",day,Presentation.Expenses[j%Presentation.Expenses.Length],60000m+period*4000m+j*8500m,"15015000000003",day.AddDays(20)),Attachment(false),day);
                Ok(await Get<RegistrarMovimiento>().EjecutarAsync(cash,new(j%3==0?"egreso":"ingreso",40000m+period*5000m+j*7000m,j%3==0?Presentation.Expenses[j%Presentation.Expenses.Length]:"Cobranza de servicios",null,null),actor));
                if(j%2==0 || (period==9 && j==1))
                {
                    var paid=period==9 && j==1 ? new DateOnly(2026,9,5) : day.AddDays(15);
                    clock.At(paid);
                    int key=period*12+j;
                    MedioEntrada[] means=j%4==0
                        ? [new TransferenciaEntrada(Key(50000+key),supplier.ImporteTotal,paid,"0000000000000000000001","0000000000000000000002",$"TR-{40000000+key:00000000}","Pago de servicios")]
                        : [new ChequeEntrada(Key(50000+key),supplier.ImporteTotal,banks[key%banks.Count],$"{40000000+key:00000000}",paid,paid.AddDays(20),"Pago a proveedor")];
                    var order=await Get<GenerarOrdenProveedor>().EjecutarAsync(new(Key(60000+key),provider,paid,"Pago de servicios",[supplier.Id],means,supplier.ImporteTotal,true),actor,true);
                    if(order.EstadoHttp!=201)throw new InvalidOperationException("No se creó la orden de pago histórica.");
                }
            }
            Console.WriteLine($"Período {date:yyyy-MM}: {HistoricalCounts[period]} viajes históricos.");
        }
        clock.At(new DateOnly(2026,7,31));
        var close=Ok(await Get<ConsultarResumenDeCierre>().EjecutarAsync(cash,actor));
        Ok(await Get<CerrarCaja>().EjecutarAsync(cash,new(true,close.Resumen!.SaldoFinal),actor));
    }
}
