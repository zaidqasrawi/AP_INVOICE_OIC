# AP Invoice Dashboard

1. Start Docker Desktop and make sure your existing SQL Server container with `APInvoiceDB` is running. Check with `docker ps`.
2. Use the existing `ConnectionStrings:DefaultConnection` in .NET User Secrets. On a new machine you can supply it temporarily in zsh instead. Skip this step if the secret is already configured.

   ```sh
   read -rs 'ConnectionStrings__DefaultConnection?SQL Server connection string: '
   export ConnectionStrings__DefaultConnection
   ```

3. From the directory containing `APInvoice.Dashboard.csproj`, run these commands with the .NET 11 SDK.

   ```sh
   dotnet restore
   PORT=5081 dotnet run --launch-profile http  
   ```

4. Open [http://localhost:5081](http://localhost:5081). Press Ctrl+C in the server terminal to stop it.
