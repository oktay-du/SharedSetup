namespace SharedSetup;
internal static class ToolDigests
{
    internal static string Get(string id)=>id switch{
        "comfy"=>"2c10f7f98ae7753a9f4210e26aff0752549091c130fae3842235d88db203c8dd",
        "docker"=>"21be97651752db3f9ac6fab7af8f713c67218b6ea04a3b185ec34ba27cc95ba3",
        "kiwix"=>"8690f84df3cfb579ab2a419d10f17cfca9e751cbcdfe7f4297097592d96dd6e0",
        "kiwixserve"=>"d423e60f86764499c0bb8851c7c56df018acf2eb3bb5e2b6c2f20ec1d8dc2163",
        "llama"=>"c00e72ac418a2466aa255397dd8eff111ee1dbab69792c156c21487092557a19",
        "lu"=>"f6d43d62aaa11eceeb9116ea732be71345e526567a473bc243d4a5b57e958be1",
        "omp"=>"5ae686f972566b7e93f2e34803dab80a545277f498d36f68ad38baf821b47040",
        "splice"=>"67faf5cda37a2f60c5d9d5cebe792e0f7ec5941c74ad0208b76765743b8e42a9",
        "studio"=>"1190884ed1e834f62cee682f7ceb0bd3cbfc94055619973eddbe3e8d036d90eb",
        "tensorfold"=>"5921c84eccf7599925fd5d6afa96a79122c7ff62ea7929c1ca6c49158fb01f18",
        "unsloth"=>"7c5a2ea1a98bc411fb3b1bd031fc830d161ed8c86d6637a27ea7d8b31f1dc562",
        _=>throw new InvalidDataException("Unknown offline package")
    };
}
