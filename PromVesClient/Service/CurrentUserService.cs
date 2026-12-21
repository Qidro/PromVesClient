using PromVesClient.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace PromVesClient.Service
{
    public class CurrentUserService
    {
        public User? CurrentUser { get; private set; }

        public bool IsAuthorized => CurrentUser != null;

        private int GraphsCount { get; set; }

        public bool UseCameraPhoto { get; set; }
        public bool UseCameraVideo { get; set; }
        public bool Recognition { get; set; }
        public void Login(User user, int graphsCount, bool useCameraPhoto, bool useCameraVideo, bool recognition)
        {
            CurrentUser = user;
            GraphsCount = graphsCount;
            UseCameraPhoto = useCameraPhoto;
            UseCameraVideo = useCameraVideo;
            Recognition = recognition;
        }
        //получение числа графиков
        public int GetGraphsCount()
        { 
            return GraphsCount;
        }
        public void Logout()
        {
            CurrentUser = null;
        }
    }
}
