namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 泛型文件仓库接口
    /// </summary>
    public interface IRepository<T> where T : class
    {
        T Load();
        void Save(T data);
        void Clear();
        bool Exists();
    }
}
